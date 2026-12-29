using System.Drawing;
using Pagelet.Document;
using Pagelet.Native;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// The open documents: switching, closing, reloading and unlocking them.
internal sealed unsafe partial class MainWindow
{
    // What is on screen, half a screen ahead and a page to go back to. Everything beyond only costs memory: most pages are drawn again in a few milliseconds.
    private const double CachedScreens = 3.5;
    private const long LeastCache = 16 << 20;
    private const long CacheLimit = 48 << 20;
    private const int PasswordWidth = 260;
    private const int PasswordHeight = 30;

    private readonly List<DocumentView> _tabs = [];
    private readonly TileCache _cache = new(CacheLimit);
    // Changed files being opened anew, by the view that stays on screen until they are ready.
    private readonly Dictionary<DocumentView, DocumentView> _successors = [];
    private DocumentView? _view;
    private InlineEdit? _password;

    // For tests, like View.
    public IReadOnlyList<DocumentView> Tabs => _tabs;

    public IReadOnlyList<TabItem> TabItems => TitleBar.Tabs(ClientSize.Width, _dpiScale, _tabs.Count, ActiveTab);

    private int ActiveTab => _view == null ? -1 : _tabs.IndexOf(_view);

    // The worker may have been started before this window existed, to have the first page sooner.
    public void Open(string path, DocumentWorker? worker = null)
    {
        var index = _tabs.FindIndex(t => t.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && _tabs[index].Error == null)
        {
            worker?.Dispose();
            Activate(index);
            return;
        }

        var view = NewView(path, worker ?? new DocumentWorker(path, _actions.Changes));
        if (_actions.RecallDocument(path) is { } state)
        {
            view.Restore(state);
        }
        else
        {
            view.Viewport.SetZoom(StartZoom);
        }

        if (index >= 0)
        {
            Replace(_tabs[index], view);
        }
        else
        {
            index = _tabs.Count;
            _tabs.Add(view);
        }

        Activate(index);
    }

    private DocumentView NewView(string path, DocumentWorker worker, bool triedPassword = false)
    {
        var view = new DocumentView(worker, path, _cache) { Copied = _actions.CopyText, TriedPassword = triedPassword };
        view.Viewport.Arrange(Arrangement.From(_settings));
        view.Annotations.Author = _settings.Author;
        worker.NotifyWith(() => PInvoke.PostMessage(Handle, WmDocumentReady, 0, 0));
        return view;
    }

    private void Activate(int index)
    {
        var view = _tabs.ElementAtOrDefault(index);
        if (view != _view)
        {
            HideEdit();
            EndEditing(accept: true);
            CloseSearch(_view);
            PInvoke.ReleaseCapture();
            if (_view != null && _tabs.Contains(_view))
            {
                _view.Rest();
            }

            (_view, _selectionBar) = (view, null);
            _pointer = view == null ? null : NewPointer(view);
            PInvoke.SetWindowText(Handle, view == null ? "Pagelet" : $"{Path.GetFileName(view.Path)} - Pagelet");
        }

        Resize();
        AskForPassword();
    }

    private void StepTab(int direction)
    {
        if (_tabs.Count > 0)
        {
            Activate((ActiveTab + direction + _tabs.Count) % _tabs.Count);
        }
    }

    private void CloseTab(int index)
    {
        if (_tabs.ElementAtOrDefault(index) is not { } view)
        {
            return;
        }

        EndEditing(accept: true);
        if (AskToSave(view))
        {
            Close(view);
        }
    }

    private void Close(DocumentView view)
    {
        var index = _tabs.IndexOf(view);
        KeepStates([view]);
        _tabs.RemoveAt(index);
        Activate(view == _view ? Math.Min(index, _tabs.Count - 1) : ActiveTab);
        DropSuccessor(view);
        view.Dispose();
    }

    private void Replace(DocumentView old, DocumentView view)
    {
        var index = _tabs.IndexOf(old);
        _tabs[index] = view;
        if (old == _view)
        {
            Activate(index);
        }

        DropSuccessor(old);
        old.Dispose();
    }

    private void KeepStates(IEnumerable<DocumentView> views)
    {
        var states = views.Where(v => !v.Viewport.IsEmpty).Select(v => (v.Path, v.Viewport.State)).ToList();
        if (states.Count > 0)
        {
            _actions.KeepStates(states);
        }
    }

    private void CollectAll()
    {
        foreach (var view in _tabs.ToList())
        {
            view.Collect();
            if (view.IsOutdated && !view.Annotations.HasChanges)
            {
                view.IsOutdated = false;
                DropSuccessor(view);
                _successors[view] = NewView(view.Path, view.Reopen());
            }

            if (_successors.TryGetValue(view, out var successor))
            {
                successor.Collect();
                FinishReload(view, successor);
            }
        }

        AskAboutRisks();
        FinishClosing();
        AskForPassword();
        Redraw();
    }

    // A file that can't be read, perhaps because it is still being written, leaves the old pages on screen.
    private void FinishReload(DocumentView view, DocumentView successor)
    {
        if (view.Annotations.HasChanges)
        {
            DropSuccessor(view);
            view.IsOutdated = true; // for when they have been taken back
        }
        else if (!successor.Viewport.IsEmpty || successor.NeedsPassword)
        {
            _successors.Remove(view);
            if (!view.Viewport.IsEmpty)
            {
                successor.Restore(view.Viewport.State);
            }

            Replace(view, successor);
        }
        else if (successor.Error != null)
        {
            DropSuccessor(view);
        }
    }

    private void DropSuccessor(DocumentView view)
    {
        if (_successors.Remove(view, out var successor))
        {
            successor.Dispose();
        }
    }

    private Rectangle PasswordField
    {
        get
        {
            var area = PageArea();
            int width = Math.Min((int)(PasswordWidth * _dpiScale), area.Width), height = (int)(PasswordHeight * _dpiScale);
            return new Rectangle(area.Left + ((area.Width - width) / 2), area.Top + ((area.Height - height) / 2), width, height);
        }
    }

    // Shows or hides the password box to suit the document on screen.
    private void AskForPassword()
    {
        if (_view is not { NeedsPassword: true })
        {
            _password?.Hide();
            return;
        }

        _password ??= new InlineEdit(Handle, PInvoke.ES_PASSWORD, PasswordKey);
        var field = PasswordField;
        field.Inflate(-(int)(8 * _dpiScale), 0);
        _password.Place(field, _text);
        if (!_password.IsVisible)
        {
            _password.Text = string.Empty;
            _password.Show();
        }
    }

    private bool PasswordKey(int key)
    {
        if (key != VkReturn)
        {
            return RunWindowKey(key);
        }

        var old = _view!;
        var view = NewView(old.Path, new DocumentWorker(old.Path, _actions.Changes, _password!.Text), triedPassword: true);
        _password.Text = string.Empty;
        if (_actions.RecallDocument(old.Path) is { } state)
        {
            view.Restore(state);
        }

        Replace(old, view);
        return true;
    }

    private void DrawPasswordField(DibSurface frame, DocumentView view)
    {
        var field = PasswordField;
        var question = field with { X = PageArea().Left, Y = field.Y - field.Height, Width = PageArea().Width };
        _text.Draw(frame.Dc, view.TriedPassword ? "Wrong password. Try again:" : "This PDF is protected. Password:", question, _palette.Icon, DRAW_TEXT_FORMAT.DT_CENTER);
        frame.Fill(field, _palette.Field);
    }
}
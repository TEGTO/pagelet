using Pagelet.App;
using Pagelet.Native;
using Pagelet.Settings;
using System.Drawing;

namespace Pagelet.Viewer;

internal sealed partial class MainWindow
{
    private bool _showsOptions;

    // For tests: null while closed.
    public Rectangle? OptionsBounds => _showsOptions ? OptionsPanel.Bounds(Bar, _dpiScale) : null;

    private IReadOnlyList<BarItem> OptionsItems => OptionsBounds is { } panel ? OptionsPanel.Items(panel, _dpiScale) : [];

    private void ShowOptions(bool isOpen)
    {
        _showsOptions = isOpen;
        Resize(); // in full screen the bar comes and goes with it
    }

    private void RunOption(ViewCommand command)
    {
        switch (command)
        {
            case ViewCommand.ShowLicence:
                _actions.OpenAddress(AppInfo.Licence);
                return;
            case ViewCommand.ShowSource:
                _actions.OpenAddress(AppInfo.Source);
                return;
            case ViewCommand.ToggleSidebar when _isFullScreen && !_showsOptions:
                return; // it isn't there, so nothing would seem to happen
            case ViewCommand.EditAuthor:
                Edit(command, OptionsPanel.AuthorOf(_settings), SetAuthor, acceptsOnLeaving: true);
                return;
            default:
                break;
        }

        Change(command switch
        {
            ViewCommand.WindowsTheme => _settings with { Theme = Theme.Windows, ThemeBefore = Theme.Windows },
            ViewCommand.DarkTheme => _settings with { Theme = Theme.Dark, ThemeBefore = Theme.Dark },
            ViewCommand.LightTheme => _settings with { Theme = Theme.Light, ThemeBefore = Theme.Light },
            ViewCommand.OpenAtFitWidth => _settings with { DefaultZoom = DefaultZoom.FitWidth },
            ViewCommand.OpenAtFitPage => _settings with { DefaultZoom = DefaultZoom.FitPage },
            ViewCommand.OpenAtActualSize => _settings with { DefaultZoom = DefaultZoom.ActualSize },
            ViewCommand.ToggleToolbar => _settings with { ShowToolbar = !_settings.ShowToolbar },
            ViewCommand.ToggleSidebar => _settings with { ShowSidebar = !_settings.ShowSidebar },
            ViewCommand.ToggleScrollBars => _settings with { ShowScrollBars = !_settings.ShowScrollBars },
            ViewCommand.ToggleSmoothScrolling => _settings with { SmoothScrolling = !_settings.SmoothScrolling },
            ViewCommand.ToggleRememberTabs => _settings with { RememberTabs = !_settings.RememberTabs },
            _ => _settings with { WriteIntoPdf = !_settings.WriteIntoPdf },
        });
        ApplyTheme();
        if (_actions.Changes.IsPreferred == _settings.WriteIntoPdf)
        {
            _actions.Changes.IsPreferred = !_settings.WriteIntoPdf;
            _tabs.ForEach(t => t.MoveChanges());
        }
    }

    // An empty name brings back that of the Windows user.
    private void SetAuthor(string typed)
    {
        var name = typed.Trim();
        Change(_settings with { Author = name == Account.Name ? string.Empty : name });
        _tabs.ForEach(t => t.Annotations.Author = _settings.Author);
    }

    private Zoom StartZoom => _settings.DefaultZoom switch
    {
        DefaultZoom.FitWidth => new Zoom(ZoomMode.FitWidth),
        DefaultZoom.ActualSize => Zoom.Custom(1),
        DefaultZoom.FitPage or _ => new Zoom(ZoomMode.FitPage),
    };
}
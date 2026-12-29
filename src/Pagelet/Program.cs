using Pagelet.App;
using Pagelet.Document;
using Pagelet.Logging;
using Pagelet.Native;
using Pagelet.Navigation;
using Pagelet.Saving;
using Pagelet.Settings;
using Pagelet.Viewer;
using Windows.Win32;

namespace Pagelet;

internal static class Program
{
    // How long another copy gets to take over the files.
    private static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(5);

    [STAThread]
    private static int Main(string[] args)
    {
        // First: the installer waits until this copy has ended.
        if (InstallerHooks.IsHook(args))
        {
            InstallerHooks.Handle(args, new OpenWithEntry(), Environment.ProcessPath!);
            return 0;
        }

#if DEBUG
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Information, DateTime.Now);
#else
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Warning, DateTime.Now);
#endif
        string[] paths = [.. args.Select(Path.GetFullPath)];
        using var instance = SingleInstance.Claim(AppPaths.InstanceName, paths, AnswerTime);
        if (instance == null)
        {
            return 0;
        }

        var (settings, warning) = SettingsStore.Load(AppPaths.SettingsFile);
        if (warning != null)
        {
            log.Warning(warning);
        }

        // Before anything slow: the document opens while the window is being created. Only the last one: it is the tab on screen.
        var changes = new ChangeStore(AppPaths.ChangesDirectory) { IsPreferred = !settings.WriteIntoPdf };
        var (session, lost) = settings.RememberTabs ? Session.Load(AppPaths.SessionFile) : (Session.Empty, null);
        var first = paths.LastOrDefault() ?? session.ActivePath;
        var worker = first == null ? null : new DocumentWorker(first, changes);
        if (lost != null)
        {
            log.Warning(lost);
        }

        var (recent, unreadable) = RecentDocuments.Load(AppPaths.RecentDocumentsFile);
        if (unreadable != null)
        {
            log.Warning(unreadable);
        }

        using var window = new MainWindow(settings, new WindowActions(
            changed => Save(() => SettingsStore.Save(AppPaths.SettingsFile, changed), log), Shell.OpenInBrowser, text => Copy(text, log), recent.Find, Keep, SaveDialog.Ask, FileDialog.AskForCopy, ColorDialog.Ask, ContextMenu.Ask, changes,
            tabs => Save(() => tabs.Save(AppPaths.SessionFile), log), key => PInvoke.GetKeyState(key) < 0));
        var isRestored = window.Restore(session, first, worker);
        foreach (var path in paths.SkipLast(1))
        {
            window.Open(path);
        }

        if (first != null)
        {
            window.Open(first, isRestored ? null : worker);
        }

        instance.Listen(more =>
        {
            foreach (var path in more)
            {
                window.Open(path);
            }

            window.BringToFront();
        });
        window.Show();
        MessageLoop.Run();
        return 0;

        void Keep(IReadOnlyList<(string Path, DocumentState State)> documents)
        {
            foreach (var (path, state) in documents)
            {
                recent.Remember(path, state);
            }

            Save(() => recent.Save(AppPaths.RecentDocumentsFile), log);
        }
    }

    private static void Copy(string text, FileLog log)
    {
        if (!Shell.CopyText(PInvoke.GetActiveWindow(), text))
        {
            log.Warning("Text was not copied: another program is using the clipboard.");
        }
    }

    private static void Save(Action write, FileLog log)
    {
        try
        {
            write();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Settings were not saved: {ex.Message}");
        }
    }
}
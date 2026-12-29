using Pagelet.App;
using Pagelet.Document;
using Pagelet.Logging;
using Pagelet.Native;
using Pagelet.Settings;
using Pagelet.Viewer;
using Windows.Win32;

namespace Pagelet;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
#if DEBUG
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Information, DateTime.Now);
#else
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Warning, DateTime.Now);
#endif
        // Before anything else: the document opens while the window is being created.
        var path = args.Length > 0 ? Path.GetFullPath(args[0]) : null;
        var worker = path == null ? null : new DocumentWorker(path);

        var (settings, warning) = SettingsStore.Load(AppPaths.SettingsFile);
        if (warning != null)
        {
            log.Warning(warning);
        }

        using var window = new MainWindow(settings, new WindowActions(changed => Save(changed, log), Shell.OpenInBrowser, text => Copy(text, log)));
        if (path != null && worker != null)
        {
            window.Open(path, worker);
        }

        window.Show();
        MessageLoop.Run();
        return 0;
    }

    private static void Copy(string text, FileLog log)
    {
        if (!Shell.CopyText(PInvoke.GetActiveWindow(), text))
        {
            log.Warning("Text was not copied: another program is using the clipboard.");
        }
    }

    private static void Save(AppSettings settings, FileLog log)
    {
        try
        {
            SettingsStore.Save(AppPaths.SettingsFile, settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Settings were not saved: {ex.Message}");
        }
    }
}
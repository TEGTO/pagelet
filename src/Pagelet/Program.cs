using Pagelet.App;
using Pagelet.Document;
using Pagelet.Logging;
using Pagelet.Viewer;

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
        if (args.Length != 1)
        {
            log.Error("Expected the path of a PDF as the only argument.");
            return 2;
        }

        try
        {
            using var document = PdfDocument.Open(Path.GetFullPath(args[0]));
            using var window = new MainWindow(document);
            window.Show();
            MessageLoop.Run();
            return 0;
        }
        catch (PdfException ex)
        {
            log.Error($"Cannot open the document: {ex.Message}");
            return 1;
        }
    }
}
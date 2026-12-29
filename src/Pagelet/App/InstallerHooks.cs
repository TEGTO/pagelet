namespace Pagelet.App;

// Velopack's Setup.exe and Update.exe start the app with --veloapp-install, -updated, -obsolete or -uninstall and wait for
// it to exit. Answered here because Velopack's own library would add about 4 MB to the exe.
internal static class InstallerHooks
{
    private const string Prefix = "--veloapp-";

    public static bool IsHook(string[] args) => args.Length > 0 && args[0].StartsWith(Prefix, StringComparison.Ordinal);

    public static void Handle(string[] args, OpenWithEntry entry, string exePath)
    {
        try
        {
            switch (args[0][Prefix.Length..])
            {
                case "install" or "updated":
                    entry.Register(exePath);
                    break;
                case "uninstall":
                    entry.Unregister();
                    break;
                default:
                    break;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            // Pagelet works without the entry, so it must not make the installer fail.
        }
    }
}
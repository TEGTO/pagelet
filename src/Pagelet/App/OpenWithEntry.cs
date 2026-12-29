using Microsoft.Win32;
using Pagelet.Native;

namespace Pagelet.App;

// Offers Pagelet under "Open with" for PDFs, for this user only. Which app opens them by default stays the user's choice.
internal sealed class OpenWithEntry(string classes = @"Software\Classes")
{
    private const string Id = "Pagelet.pdf";

    private readonly string _type = $@"{classes}\{Id}";
    private readonly string _offers = $@"{classes}\.pdf\OpenWithProgids";

    public void Register(string exePath)
    {
        using (var type = Registry.CurrentUser.CreateSubKey(_type))
        {
            type.SetValue(null, "PDF document");
        }

        using (var icon = Registry.CurrentUser.CreateSubKey($@"{_type}\DefaultIcon"))
        {
            icon.SetValue(null, $"\"{exePath}\",0");
        }

        using (var command = Registry.CurrentUser.CreateSubKey($@"{_type}\shell\open\command"))
        {
            command.SetValue(null, $"\"{exePath}\" \"%1\"");
        }

        using (var offers = Registry.CurrentUser.CreateSubKey(_offers))
        {
            offers.SetValue(Id, string.Empty);
        }

        Shell.AnnounceFileTypes();
    }

    // Leaves what other apps registered.
    public void Unregister()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_type, throwOnMissingSubKey: false);
        using (var offers = Registry.CurrentUser.OpenSubKey(_offers, writable: true))
        {
            offers?.DeleteValue(Id, throwOnMissingValue: false);
        }

        Shell.AnnounceFileTypes();
    }
}
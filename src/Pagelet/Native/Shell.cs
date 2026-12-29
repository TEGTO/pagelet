using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Memory;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Native;

internal static unsafe class Shell
{
    private const uint CfUnicodeText = 13;
    private const int OpenAttempts = 10;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(25);

    // Only for addresses that passed PageLink.IsSafe: Windows would start a program just as willingly.
    public static void OpenInBrowser(string address)
    {
        fixed (char* verb = "open")
        fixed (char* target = address)
        {
            _ = PInvoke.ShellExecute(HWND.Null, verb, target, null, null, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
        }
    }

    // Explorer otherwise shows the old "Open with" list until the next sign-in.
    public static void AnnounceFileTypes() => PInvoke.SHChangeNotify(SHCNE_ID.SHCNE_ASSOCCHANGED, SHCNF_FLAGS.SHCNF_IDLIST, null, null);

    // False if another program keeps the clipboard to itself or memory runs out.
    public static bool CopyText(HWND owner, string text)
    {
        var attempt = 1;
        while (!PInvoke.OpenClipboard(owner))
        {
            if (attempt++ == OpenAttempts)
            {
                return false;
            }

            Thread.Sleep(RetryDelay);
        }

        try
        {
            _ = PInvoke.EmptyClipboard();
            var memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE | GLOBAL_ALLOC_FLAGS.GMEM_ZEROINIT, (nuint)(text.Length + 1) * sizeof(char));
            if (memory.IsNull)
            {
                return false;
            }

            text.CopyTo(new Span<char>(PInvoke.GlobalLock(memory), text.Length));
            _ = PInvoke.GlobalUnlock(memory);
            if (PInvoke.SetClipboardData(CfUnicodeText, new HANDLE(memory.Value)).IsNull)
            {
                _ = PInvoke.GlobalFree(memory); // still ours: the clipboard only takes it over on success
                return false;
            }

            return true;
        }
        finally
        {
            _ = PInvoke.CloseClipboard();
        }
    }
}
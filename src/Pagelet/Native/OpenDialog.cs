using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls.Dialogs;

namespace Pagelet.Native;

internal static unsafe class OpenDialog
{
    private const int MaxPath = 32768;

    public static string? AskForPdf(HWND owner)
    {
        var path = new char[MaxPath];
        fixed (char* file = path, filter = "PDF files\0*.pdf\0All files\0*.*\0\0")
        {
            var options = new OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = filter,
                lpstrFile = file,
                nMaxFile = MaxPath,
                Flags = OPEN_FILENAME_FLAGS.OFN_EXPLORER | OPEN_FILENAME_FLAGS.OFN_FILEMUSTEXIST | OPEN_FILENAME_FLAGS.OFN_HIDEREADONLY | OPEN_FILENAME_FLAGS.OFN_NOCHANGEDIR,
            };
            return PInvoke.GetOpenFileName(&options) ? new string(file) : null;
        }
    }
}
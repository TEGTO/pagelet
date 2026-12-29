using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls.Dialogs;

namespace Pagelet.Native;

internal static unsafe class FileDialog
{
    private const int MaxPath = 32768;

    public static string? AskForPdf(HWND owner) => Ask(owner, string.Empty, isSaving: false);

    // Asks before an existing file is chosen.
    public static string? AskForCopy(HWND owner, string suggested) => Ask(owner, suggested, isSaving: true);

    private static string? Ask(HWND owner, string suggested, bool isSaving)
    {
        var path = new char[MaxPath];
        suggested.CopyTo(path);
        var flags = isSaving ? OPEN_FILENAME_FLAGS.OFN_OVERWRITEPROMPT | OPEN_FILENAME_FLAGS.OFN_PATHMUSTEXIST : OPEN_FILENAME_FLAGS.OFN_FILEMUSTEXIST;
        fixed (char* file = path, filter = "PDF files\0*.pdf\0All files\0*.*\0\0", extension = "pdf")
        {
            var options = new OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = filter,
                lpstrFile = file,
                nMaxFile = MaxPath,
                lpstrDefExt = extension,
                Flags = OPEN_FILENAME_FLAGS.OFN_EXPLORER | flags | OPEN_FILENAME_FLAGS.OFN_HIDEREADONLY | OPEN_FILENAME_FLAGS.OFN_NOCHANGEDIR,
            };
            var isChosen = isSaving ? PInvoke.GetSaveFileName(&options) : PInvoke.GetOpenFileName(&options);
            return isChosen ? new string(file) : null;
        }
    }
}
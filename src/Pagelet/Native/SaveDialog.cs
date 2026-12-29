using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Native;

internal enum SaveChoice
{
    Cancel,
    Save,
    Other,
}

// Save and Other are the texts of the first two buttons; the third is Cancel.
internal sealed record SaveQuestion(string Title, string Detail, string Save, string Other);

internal static unsafe class SaveDialog
{
    public static SaveChoice Ask(HWND owner, SaveQuestion question)
    {
        fixed (char* title = "Pagelet", main = question.Title, detail = question.Detail, save = question.Save, other = question.Other)
        {
            var buttons = stackalloc TASKDIALOG_BUTTON[]
            {
                new() { nButtonID = (int)MESSAGEBOX_RESULT.IDYES, pszButtonText = save },
                new() { nButtonID = (int)MESSAGEBOX_RESULT.IDNO, pszButtonText = other },
            };
            var dialog = new TASKDIALOGCONFIG
            {
                cbSize = (uint)sizeof(TASKDIALOGCONFIG),
                hwndParent = owner,
                dwFlags = TASKDIALOG_FLAGS.TDF_ALLOW_DIALOG_CANCELLATION | TASKDIALOG_FLAGS.TDF_POSITION_RELATIVE_TO_WINDOW,
                dwCommonButtons = TASKDIALOG_COMMON_BUTTON_FLAGS.TDCBF_CANCEL_BUTTON,
                pszWindowTitle = title,
                pszMainInstruction = main,
                pszContent = detail,
                cButtons = 2,
                pButtons = buttons,
                nDefaultButton = (int)MESSAGEBOX_RESULT.IDYES,
            };
            int pressed;
            _ = PInvoke.TaskDialogIndirect(&dialog, &pressed, null, null);
            return (MESSAGEBOX_RESULT)pressed switch
            {
                MESSAGEBOX_RESULT.IDYES => SaveChoice.Save,
                MESSAGEBOX_RESULT.IDNO => SaveChoice.Other,
                _ => SaveChoice.Cancel,
            };
        }
    }
}
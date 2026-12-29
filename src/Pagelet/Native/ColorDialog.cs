using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls.Dialogs;

namespace Pagelet.Native;

internal static unsafe class ColorDialog
{
    private const int CustomColors = 16;

    // Kept while the program runs, as the dialog offers to fill them.
    private static readonly COLORREF[] Custom = new COLORREF[CustomColors];

    // Colours are 0xFFRRGGBB. Null when cancelled.
    public static uint? Ask(HWND owner, uint color)
    {
        fixed (COLORREF* custom = Custom)
        {
            var options = new CHOOSECOLORW
            {
                lStructSize = (uint)sizeof(CHOOSECOLORW),
                hwndOwner = owner,
                rgbResult = TextPainter.ColorRef(color),
                lpCustColors = custom,
                Flags = CHOOSECOLOR_FLAGS.CC_RGBINIT | CHOOSECOLOR_FLAGS.CC_FULLOPEN,
            };
            return PInvoke.ChooseColor(&options) ? 0xFF000000 | TextPainter.ColorRef(options.rgbResult.Value).Value : null;
        }
    }
}
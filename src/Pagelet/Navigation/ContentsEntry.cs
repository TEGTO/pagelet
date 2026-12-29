using System.Drawing;

namespace Pagelet.Navigation;

// One line of the PDF's own contents tree. The page is -1 when it leads to none.
internal sealed record ContentsEntry(int Level, string Title, int Page, PointF Target, bool IsOpen);
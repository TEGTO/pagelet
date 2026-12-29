using System.Drawing;

namespace Pagelet.Navigation;

// Leads to a place in the document, or to an address when there is one.
internal sealed record PageLink(RectangleF Area, int Page, PointF Target, string? Address)
{
    // Anything else, such as a link that starts a program or opens a file, could harm.
    public bool IsSafe => Address == null
        || (Uri.TryCreate(Address, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto");
}
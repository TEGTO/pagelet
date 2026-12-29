namespace Pagelet.Navigation;

// One of the reader's own, unlike the entries of the PDF's contents. The page is -1 when it leads to none.
internal sealed record Bookmark(int Id, string Title, int Page, float Y);
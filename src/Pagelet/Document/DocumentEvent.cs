using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Navigation;
using Pagelet.Search;
using Pagelet.Selection;
using Pagelet.Viewer;

namespace Pagelet.Document;

internal abstract record DocumentEvent;

internal sealed record OpenFailed(string Reason, bool PasswordNeeded) : DocumentEvent;

// Sent twice: at once with every page assumed to be like the first, then with the real sizes.
internal sealed record PagesMeasured(SizeF[] Sizes) : DocumentEvent;

internal sealed record LabelsRead(string[] Labels) : DocumentEvent;

// Empty if the document has none or they could not be read.
internal sealed record ContentsRead(ContentsEntry[] Entries) : DocumentEvent;

// Another program wrote new content into the file.
internal sealed record FileChanged : DocumentEvent;

internal sealed record TileRendered(TileImage Image) : DocumentEvent;

internal sealed record TileFailed(TileKey Key, string Reason) : DocumentEvent;

// What lies on a page. Whatever could not be read is empty.
internal sealed record PageRead(int Page, PageText Text, PageLink[] Links, Annotation[] Annotations) : DocumentEvent;

// Sent once, if annotations can't be saved into the file.
internal sealed record EditingForbidden(string Reason) : DocumentEvent;

// Answers every edit that worked. No pages when there was nothing to undo.
internal sealed record PagesEdited(PageRead[] Pages, bool CanUndo, bool CanRedo, bool IsUndo) : DocumentEvent;

internal sealed record EditFailed(string Reason) : DocumentEvent;

// The error is null if the file now holds all changes.
internal sealed record SaveEnded(string? Error) : DocumentEvent;

// Only sent for pages that have some.
internal sealed record AnnotationsRead(int Page, Annotation[] Annotations) : DocumentEvent;

internal sealed record AnnotationsListed : DocumentEvent;

// Only sent for pages with matches.
internal sealed record PageSearched(SearchQuery Query, int Page, TextSpan[] Matches) : DocumentEvent;

internal sealed record SearchEnded(SearchQuery Query) : DocumentEvent;

internal sealed record TextCopied(string Text) : DocumentEvent;
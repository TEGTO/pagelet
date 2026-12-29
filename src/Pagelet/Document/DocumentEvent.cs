using System.Drawing;
using Pagelet.Viewer;

namespace Pagelet.Document;

internal abstract record DocumentEvent;

internal sealed record OpenFailed(string Reason) : DocumentEvent;

// Sent twice: at once with every page assumed to be like the first, then with the real sizes.
internal sealed record PagesMeasured(SizeF[] Sizes) : DocumentEvent;

internal sealed record LabelsRead(string[] Labels) : DocumentEvent;

internal sealed record TileRendered(TileImage Image) : DocumentEvent;

internal sealed record TileFailed(TileKey Key, string Reason) : DocumentEvent;
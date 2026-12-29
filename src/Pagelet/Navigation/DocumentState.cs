using Pagelet.Viewer;

namespace Pagelet.Navigation;

// Everything needed to show a document the way it was left.
internal sealed record DocumentState(Place Place, double Across, Zoom Zoom, int Rotation);
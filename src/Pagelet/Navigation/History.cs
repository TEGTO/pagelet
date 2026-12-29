namespace Pagelet.Navigation;

// A height on a page, as a share of the page's own height, so it survives zooming.
internal readonly record struct Place(int Page, double Offset);

internal sealed class History
{
    private readonly Stack<Place> _back = [];
    private readonly Stack<Place> _forward = [];

    public void Leave(Place place)
    {
        _back.Push(place);
        _forward.Clear();
    }

    public Place? Back(Place current) => Move(_back, _forward, current);

    public Place? Forward(Place current) => Move(_forward, _back, current);

    private static Place? Move(Stack<Place> from, Stack<Place> to, Place current)
    {
        if (!from.TryPop(out var place))
        {
            return null;
        }

        to.Push(current);
        return place;
    }
}
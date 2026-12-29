using Pagelet.Settings;

namespace Pagelet.Viewer;

// How many pages stand side by side, whether the first has a row of its own as the cover of a book does, and whether the rows follow each other or are shown one at a time.
internal readonly record struct Arrangement(int Columns, bool FirstAlone, bool IsContinuous)
{
    private const int OverviewColumns = 3;

    public static Arrangement Column { get; } = new(1, false, true);

    public static Arrangement From(AppSettings settings) => settings.ViewMode switch
    {
        ViewMode.FacingPages => new(2, false, settings.IsContinuous),
        ViewMode.FacingWithCover => new(2, true, settings.IsContinuous),
        ViewMode.Overview => new(OverviewColumns, false, settings.IsContinuous),
        ViewMode.SinglePage or _ => new(1, false, settings.IsContinuous),
    };
}
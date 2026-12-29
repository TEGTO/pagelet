namespace Pagelet.Viewer;

internal enum ZoomMode
{
    FitWidth,
    FitPage,
    Custom,
}

internal readonly record struct Zoom(ZoomMode Mode, float Factor = 1)
{
    public const float Min = 0.1f;
    public const float Max = 8;

    public static Zoom Custom(float factor) => new(ZoomMode.Custom, Math.Clamp(factor, Min, Max));
}
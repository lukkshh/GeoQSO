namespace GeoQSO.Core;

public sealed record DesktopLayout
{
    public bool SidebarCollapsed { get; init; }
    public bool MapToolbarExpanded { get; init; }
    public DesktopBounds? Window { get; init; }
    public bool Maximized { get; init; }
    public double EditorShare { get; init; } = .43;
    public double UpperShare { get; init; } = .64;
    public Dictionary<string, DeskColumn[]> Columns { get; init; } = [];
}

public sealed record DeskColumn(string Field, int Order, double Width);

public readonly record struct DesktopBounds(int Left, int Top, int Width, int Height)
{
    public DesktopBounds FitInto(DesktopBounds work, int minimumWidth, int minimumHeight)
    {
        var width = Math.Clamp(Width, Math.Min(minimumWidth, work.Width), work.Width);
        var height = Math.Clamp(Height, Math.Min(minimumHeight, work.Height), work.Height);
        return new(Math.Clamp(Left, work.Left, work.Left + work.Width - width),
            Math.Clamp(Top, work.Top, work.Top + work.Height - height), width, height);
    }
}

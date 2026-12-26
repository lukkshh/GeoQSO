using GeoQSO.Core;
using GeoQSO.Infrastructure;

namespace GeoQSO.Tests;

public sealed class DesktopLayoutTests
{
    [Theory]
    [InlineData(1024, 768)]
    [InlineData(1280, 720)]
    [InlineData(1366, 768)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    [InlineData(3840, 2160)]
    public void OffscreenRestoreFitsAvailableWorkAreaAtEachScale(int width, int height)
    {
        var area = new DesktopBounds(-width, 0, width, height - 40);
        foreach (var scale in new[] { 1, 1.25, 1.5, 2 })
        {
            var fitted = new DesktopBounds(4500, -100, 2400, 1600)
                .FitInto(area, (int)(500 * scale), (int)(365 * scale));
            Assert.InRange(fitted.Left, area.Left, area.Left + area.Width - fitted.Width);
            Assert.InRange(fitted.Top, area.Top, area.Top + area.Height - fitted.Height);
            Assert.InRange(fitted.Width, Math.Min(area.Width, (int)(500 * scale)), area.Width);
        }
    }

    [Fact]
    public void SidebarPlacementAndColumnsRoundTrip()
    {
        var directory = Directory.CreateTempSubdirectory("GeoQSO-layout-");
        try
        {
            var store = new PreferencesStore(Path.Combine(directory.FullName, "preferences.json"));
            Assert.False(store.Read().Desktop.SidebarCollapsed);
            var original = new DesktopLayout
            {
                Window = new DesktopBounds(-1350, 40, 1187, 711), Maximized = true, SidebarCollapsed = true,
                EditorShare = .36, UpperShare = .58,
                Columns = new() { ["DashboardGrid"] = [new DeskColumn("Callsign", 1, 140)] }
            };
            store.Write(new LoggingPreferences { Desktop = original });
            var restored = store.Read().Desktop;
            Assert.Equal(original with { Columns = restored.Columns }, restored);
            Assert.Equal(original.Columns["DashboardGrid"], restored.Columns["DashboardGrid"]);
        }
        finally { directory.Delete(recursive: true); }
    }
}

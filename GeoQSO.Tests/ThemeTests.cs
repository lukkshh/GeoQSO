using System.Globalization;
using System.Xml.Linq;

namespace GeoQSO.Tests;

public sealed class ThemeTests
{
    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void PaletteKeepsTextReadableOnCommonSurfaces(string theme)
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var palette = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Themes", $"{theme}.xaml"))
            .Root!.Elements().ToDictionary(e => e.Attribute(xaml + "Key")!.Value, e => e.Attribute("Color")!.Value);
        foreach (var surface in new[] { "WindowBackground", "SidebarBackground", "Surface", "ElevatedSurface", "InputBackground", "Hover", "Selected" })
            Assert.True(Contrast(palette["PrimaryTextBrush"], palette[surface + "Brush"]) >= 4.5, surface);
        foreach (var role in new[] { "SecondaryText", "Success", "Warning", "Error" })
            Assert.True(Contrast(palette[role + "Brush"], palette["WindowBackgroundBrush"]) >= 4.5, role);
        foreach (var role in new[] { "PrimaryAction", "PrimaryActionHover", "PrimaryActionPressed" })
            Assert.True(Contrast(palette["AccentForegroundBrush"], palette[role + "Brush"]) >= 4.5, role);
    }

    private static double Contrast(string a, string b)
    {
        static double Luminance(string hex)
        {
            static double Linear(double value) => value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
            double Channel(int index) => Linear(int.Parse(hex.AsSpan(index, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d);
            return .2126 * Channel(1) + .7152 * Channel(3) + .0722 * Channel(5);
        }

        var x = Luminance(a);
        var y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
}

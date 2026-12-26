using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GeoQSO.Tests;

public sealed class LocalizationTests
{
    [Fact]
    public void AllLanguagesDefineEveryInterfaceKeyAndGeorgianUsesGeorgianScript()
    {
        var files = Path.Combine(AppContext.BaseDirectory, "LocalizationFiles");
        var english = Read(files, "en-US");
        var georgian = Read(files, "ka-GE");
        var russian = Read(files, "ru-RU");
        Assert.Equal(english.Keys.Order(), georgian.Keys.Order());
        Assert.Equal(english.Keys.Order(), russian.Keys.Order());
        foreach (var key in english.Keys.Except(new[] { "Utc", "Dxcc", "Qth" }))
            Assert.Matches("[ა-ჰ]", georgian[key]);
        var xaml = File.ReadAllText(Path.Combine(files, "MainWindow.xaml"));
        foreach (Match match in Regex.Matches(xaml, @"\{DynamicResource (\w+)\}"))
            if (!match.Groups[1].Value.EndsWith("Brush", StringComparison.Ordinal))
                Assert.Contains(match.Groups[1].Value, georgian.Keys);
        Assert.Equal("ახალი კავშირი", georgian["NewQso"]);
    }

    private static Dictionary<string, string> Read(string path, string culture)
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(Path.Combine(path, $"Strings.{culture}.xaml")).Root!.Elements()
            .ToDictionary(item => item.Attribute(xaml + "Key")!.Value, item => item.Value);
    }
}

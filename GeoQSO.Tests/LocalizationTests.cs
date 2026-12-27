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
        foreach (var name in new[] { "MainWindow.xaml", "WorldMapView.xaml" })
        {
            var xaml = File.ReadAllText(Path.Combine(files, name));
            foreach (Match match in Regex.Matches(xaml, @"\{(?:DynamicResource|local:Localize) (\w+)\}"))
                if (!match.Groups[1].Value.EndsWith("Brush", StringComparison.Ordinal))
                    Assert.Contains(match.Groups[1].Value, georgian.Keys);
        }
        Assert.Equal("ახალი კავშირი", georgian["NewQso"]);
    }

    [Fact]
    public void EveryTableColumnUsesAnObservableTranslation()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "LocalizationFiles", "MainWindow.xaml");
        var columns = XDocument.Load(path).Descendants()
            .Where(element => element.Name.LocalName is "DataGridTextColumn" or "DataGridTemplateColumn").ToList();
        Assert.NotEmpty(columns);
        Assert.All(columns, column => Assert.StartsWith("{local:Localize ", (string?)column.Attribute("Header")));
    }

    [Fact]
    public void MapPayloadAndCodeMessagesHaveResourceEntries()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "LocalizationFiles");
        var strings = Read(folder, "en-US");
        var map = File.ReadAllText(Path.Combine(folder, "WorldMapView.xaml.cs"));
        var labels = Regex.Match(map, @"LabelKeys\s*=\s*\[(.*?)\];", RegexOptions.Singleline);
        Assert.True(labels.Success);
        var files = Directory.EnumerateFiles(folder, "*.cs").Select(File.ReadAllText);
        var literals = files.SelectMany(code => Regex.Matches(code,
            @"(?:\bText\(|\b(?:Status|PickError|LocationError|DirectoryStatus|Error)Key\s*=\s*|\bDescribe\(\w+,\s*)""([A-Za-z]\w*)""")
            .Select(match => match.Groups[1].Value));
        foreach (var key in Regex.Matches(labels.Groups[1].Value, @"""(\w+)""")
            .Select(match => match.Groups[1].Value).Concat(literals).Distinct())
            Assert.Contains(key, strings.Keys);
    }

    [Fact]
    public void GeorgianExitActionsUseTheApprovedWording()
    {
        var strings = Read(Path.Combine(AppContext.BaseDirectory, "LocalizationFiles"), "ka-GE");
        Assert.Equal("შეუნახავი კავშირი", strings["UnsavedQso"]);
        Assert.Equal("შენახვა და დახურვა", strings["SaveAndExit"]);
        Assert.Equal("შენახვის გარეშე დახურვა", strings["ExitWithoutSaving"]);
        Assert.Equal("გაუქმება", strings["Cancel"]);
        Assert.Equal("მიმდინარე კავშირი არ არის შენახული. გსურთ პროგრამის დახურვა შენახვის გარეშე?",
            strings["UnsavedQsoExit"]);
        Assert.DoesNotContain(strings.Values, value => value.Contains("უგულებელყოფა", StringComparison.Ordinal));
    }

    private static Dictionary<string, string> Read(string path, string culture)
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(Path.Combine(path, $"Strings.{culture}.xaml")).Root!.Elements()
            .ToDictionary(item => item.Attribute(xaml + "Key")!.Value, item => item.Value);
    }
}

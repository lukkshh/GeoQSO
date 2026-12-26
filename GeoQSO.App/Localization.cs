using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace GeoQSO.App;

public static class Localization
{
    public static string SupportedLanguage(string? language) => language switch
    {
        "en-US" => "en-US",
        "ru-RU" => "ru-RU",
        _ => "ka-GE"
    };

    public static void Apply(string? language)
    {
        var culture = CultureInfo.GetCultureInfo(SupportedLanguage(language));
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var index = dictionaries.ToList().FindIndex(dictionary =>
            dictionary.Source?.OriginalString.Contains("Strings.", StringComparison.Ordinal) == true);
        var resource = new ResourceDictionary { Source = new Uri($"Strings.{culture.Name}.xaml", UriKind.Relative) };
        if (index < 0) dictionaries.Add(resource);
        else dictionaries[index] = resource;
        if (Application.Current.MainWindow is { } window)
            window.Language = XmlLanguage.GetLanguage(culture.IetfLanguageTag);
    }

    public static string Text(string key) => (string)Application.Current.FindResource(key);
}

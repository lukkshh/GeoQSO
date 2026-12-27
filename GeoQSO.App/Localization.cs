using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace GeoQSO.App;

public static class Localization
{
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("ka-GE");
    public static LocalizedStrings Strings { get; } = new();
    public static event Action? Changed;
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
        Culture = culture;
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var index = dictionaries.ToList().FindIndex(dictionary =>
            dictionary.Source?.OriginalString.Contains("Strings.", StringComparison.Ordinal) == true);
        var resource = new ResourceDictionary { Source = new Uri($"Strings.{culture.Name}.xaml", UriKind.Relative) };
        if (index < 0) dictionaries.Add(resource);
        else dictionaries[index] = resource;
        if (Application.Current.MainWindow is { } window)
            window.Language = XmlLanguage.GetLanguage(culture.IetfLanguageTag);
        Strings.Refresh();
        Changed?.Invoke();
    }

    public static string Text(string key) => key.Length == 0 ? "" : (string)Application.Current.FindResource(key);
}

public sealed class LocalizedStrings : INotifyPropertyChanged
{
    public string this[string key] => Localization.Text(key);
    public string Language => Localization.Culture.Name;
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Refresh()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
    }
}

public sealed class LocalizeExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{key}]") { Source = Localization.Strings, Mode = BindingMode.OneWay }
            .ProvideValue(serviceProvider);
}

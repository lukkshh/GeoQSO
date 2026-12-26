using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace GeoQSO.App;

public sealed class FlagImageConverter : IValueConverter
{
    private readonly Dictionary<string, BitmapImage?> images = new(StringComparer.Ordinal);

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string code || code.Length is < 2 or > 6 ||
            code.Any(character => !char.IsAsciiLetterLower(character) && character != '-'))
            return null;
        if (images.TryGetValue(code, out var existing)) return existing;
        var uri = new Uri(Path.Combine(AppContext.BaseDirectory, "Map", "flags", code + ".png"));
        try
        {
            var image = new BitmapImage(uri);
            image.Freeze();
            images[code] = image;
            return image;
        }
        catch (System.IO.IOException)
        {
            images[code] = null;
            return null;
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}

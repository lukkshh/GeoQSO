using System.Globalization;
using System.Text.RegularExpressions;

namespace GeoQSO.Core;

public static class RadioInput
{
    public static bool TryDecimal(string text, out double value) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    public static bool IsCallsign(string value) => value.Length <= 32 &&
        Regex.IsMatch(value, "^(?=.*[A-Z])(?=.*[0-9])[A-Z0-9]+(/[A-Z0-9]+)*$", RegexOptions.CultureInvariant);

    public static string NormalizeCallsign(string value) => value.Trim().ToUpperInvariant();
}

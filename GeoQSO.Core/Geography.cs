namespace GeoQSO.Core;

public readonly record struct GeoPoint(double Latitude, double Longitude)
{
    public static GeoPoint? Create(double? latitude, double? longitude) =>
        latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180
            ? new GeoPoint(latitude.Value, longitude.Value) : null;
}

public readonly record struct RadioPath(double Kilometers, double? Bearing)
{
    public static RadioPath? Between(GeoPoint? origin, GeoPoint? destination)
    {
        if (origin is not { } a || destination is not { } b) return null;
        const double radians = Math.PI / 180;
        var phi1 = a.Latitude * radians;
        var phi2 = b.Latitude * radians;
        var deltaPhi = phi2 - phi1;
        var deltaLongitude = (b.Longitude - a.Longitude) * radians;
        var h = Math.Pow(Math.Sin(deltaPhi / 2), 2) +
                Math.Cos(phi1) * Math.Cos(phi2) * Math.Pow(Math.Sin(deltaLongitude / 2), 2);
        var angle = 2 * Math.Asin(Math.Sqrt(Math.Clamp(h, 0, 1)));
        var y = Math.Sin(deltaLongitude) * Math.Cos(phi2);
        var x = Math.Cos(phi1) * Math.Sin(phi2) - Math.Sin(phi1) * Math.Cos(phi2) * Math.Cos(deltaLongitude);
        double? bearing = Math.Abs(x) + Math.Abs(y) < 1e-12 ? null : (Math.Atan2(y, x) / radians + 360) % 360;
        return new RadioPath(6371.0088 * angle, bearing);
    }

    public static int CardinalIndex(double bearing) => (int)Math.Floor((bearing + 22.5) / 45) % 8;
}

public static class Maidenhead
{
    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWX";
    private const string Digits = "0123456789";
    private static readonly (int Radix, string Characters)[] Pairs =
        [(18, Letters), (10, Digits), (24, Letters), (10, Digits), (24, Letters), (10, Digits)];

    public static GeoPoint? Decode(string input)
    {
        var value = input.Trim().ToUpperInvariant();
        if (value.Length < 2 || value.Length > 12 || value.Length % 2 != 0) return null;
        double latitude = -90, longitude = -180, height = 180, width = 360;
        for (var pair = 0; pair < value.Length / 2; pair++)
        {
            var (radix, characters) = Pairs[pair];
            var x = characters.IndexOf(value[pair * 2]);
            var y = characters.IndexOf(value[pair * 2 + 1]);
            if (x < 0 || y < 0 || x >= radix || y >= radix) return null;
            width /= radix;
            height /= radix;
            longitude += x * width;
            latitude += y * height;
        }
        return new GeoPoint(latitude + height / 2, longitude + width / 2);
    }

    public static string Encode(GeoPoint point, int precision = 6)
    {
        if (precision < 2 || precision > 12 || precision % 2 != 0)
            throw new ArgumentOutOfRangeException(nameof(precision));
        var longitude = Math.Min(point.Longitude + 180, Math.BitDecrement(360d));
        var latitude = Math.Min(point.Latitude + 90, Math.BitDecrement(180d));
        double width = 360, height = 180;
        Span<char> result = stackalloc char[precision];
        for (var pair = 0; pair < precision / 2; pair++)
        {
            var (radix, characters) = Pairs[pair];
            width /= radix;
            height /= radix;
            var x = Math.Clamp((int)(longitude / width), 0, radix - 1);
            var y = Math.Clamp((int)(latitude / height), 0, radix - 1);
            result[pair * 2] = characters[x];
            result[pair * 2 + 1] = characters[y];
            longitude -= x * width;
            latitude -= y * height;
        }
        return new string(result);
    }
}

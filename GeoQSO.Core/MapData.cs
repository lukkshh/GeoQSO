using System.Globalization;
using System.Text.Json;

namespace GeoQSO.Core;

public sealed record MapPreferences
{
    public string Layer { get; init; } = "Auto";
    public bool AutoCenter { get; init; } = true;
    public bool ShowLines { get; init; } = true;
    public bool Grayline { get; init; }
    public bool Cluster { get; init; } = true;
    public bool SyncSearch { get; init; } = true;
    public string Contacts { get; init; } = "Filtered";
    public double EditorWidth { get; init; } = 420;
    public double MapHeight { get; init; } = 365;
    public GeoPoint? Center { get; init; }
    public double Zoom { get; init; } = 2;
    public string CustomTileUrl { get; init; } = "";
    public string CustomAttribution { get; init; } = "";

    public static bool IsCustomTileTemplate(string url) =>
        url.Length <= 500 && url.Contains("{z}", StringComparison.Ordinal) &&
        url.Contains("{x}", StringComparison.Ordinal) && url.Contains("{y}", StringComparison.Ordinal) &&
        Uri.TryCreate(url.Replace("{z}", "0").Replace("{x}", "0").Replace("{y}", "0"),
            UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 && !uri.IsLoopback &&
        uri.HostNameType == UriHostNameType.Dns && uri.Host.Contains('.');
}

public sealed record MapMarker(long Id, string Callsign, GeoPoint Point, string Country, string Flag,
    int? Dxcc, int? CqZone, int? ItuZone, string Grid, string Source, string Accuracy,
    double? Distance, double? Bearing, string Operator, string Qth, string Transceiver,
    string Antenna, string FrequencyMode)
{
    public static MapMarker? FromStation(StationProfile station) => station.Location is { } point
        ? new(0, station.Callsign, point, station.Country, "", null, station.CqZone, station.ItuZone,
            station.Grid, "", "", null, null, station.OperatorName, station.Qth, station.Transceiver,
            station.Antenna, "") : null;

    public static MapMarker? FromContact(Qso qso, GeoPoint? liveOrigin = null, bool live = false)
    {
        if (GeoPoint.Create(qso.Latitude, qso.Longitude) is not { } point) return null;
        var computed = RadioPath.Between(liveOrigin, point);
        var accuracy = qso.LocationAccuracy == LocationAccuracy.Unspecified ? qso.LocationSource switch
        {
            LocationSource.CountryApproximation => LocationAccuracy.EntityLevel,
            LocationSource.GridLocator => LocationAccuracy.GridCell,
            LocationSource.OnlineDirectory or LocationSource.Manual => LocationAccuracy.ReportedCoordinates,
            _ => LocationAccuracy.Unspecified
        } : qso.LocationAccuracy;
        return new(qso.Id, qso.Callsign, point, qso.Country, qso.FlagCode, qso.Dxcc, qso.CqZone,
            qso.ItuZone, qso.Grid, qso.LocationSource.ToString(), accuracy.ToString(),
            live ? computed?.Kilometers : qso.Distance, live ? computed?.Bearing : qso.Bearing,
            qso.OperatorName, qso.Qth, "", "", qso.Frequency > 0
                ? $"{qso.Frequency.ToString("G", CultureInfo.InvariantCulture)} MHz · {qso.Mode}" : qso.Mode);
    }
}

public sealed record MapMessage(string Kind, long? Id = null, GeoPoint? Point = null, double? Zoom = null,
    string? Link = null, int? Count = null, int? SelectionEpoch = null, int? MeasurementEpoch = null)
{
    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 16
    };

    public static MapMessage? Parse(string json)
    {
        if (json.Length > 1024) return null;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("kind", out var type) ||
                type.ValueKind != JsonValueKind.String) return null;
            var kind = type.GetString();
            if (kind is "ready" or "tilesUnavailable" or "tilesAvailable") return new(kind);
            var selectionEpoch = ReadEpoch(root, "selectionEpoch");
            if (kind == "escapeSelection")
                return selectionEpoch.HasValue ? new(kind, SelectionEpoch: selectionEpoch) : null;
            if (kind is "open" or "select")
                return root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number &&
                    id.TryGetInt64(out var key) && key is > 0 and <= 9007199254740991 &&
                    (kind == "open" || selectionEpoch.HasValue) ? new(kind, Id: key, SelectionEpoch: selectionEpoch) : null;
            if (kind is "rendered" or "features" or "appearance")
                return root.TryGetProperty("count", out var count) && count.ValueKind == JsonValueKind.Number &&
                    count.TryGetInt32(out var number) && number >= 0 && (kind != "features" || number <= 15) && (kind != "appearance" || number <= 1) ? new(kind, Count: number) : null;
            if (kind == "link")
                return root.TryGetProperty("link", out var link) && link.ValueKind == JsonValueKind.String &&
                    link.GetString() is "osm" or "naturalEarth" or "elevation" ? new(kind, Link: link.GetString()) : null;
            var measurementEpoch = ReadEpoch(root, "measurementEpoch");
            if (kind == "stopMeasurement")
                return measurementEpoch.HasValue ? new(kind, MeasurementEpoch: measurementEpoch) : null;
            if (kind is not ("pick" or "viewport" or "measure")) return null;
            if (!TryNumber(root, "latitude", out var latitude) || !TryNumber(root, "longitude", out var longitude) ||
                GeoPoint.Create(latitude, longitude) is not { } point) return null;
            if (kind == "pick") return new(kind, Point: point);
            if (kind == "measure")
                return measurementEpoch.HasValue ? new(kind, Point: point, MeasurementEpoch: measurementEpoch) : null;
            return TryNumber(root, "zoom", out var zoom) && zoom is >= 0 and <= 20
                ? new(kind, Point: point, Zoom: zoom) : null;
        }
        catch (JsonException) { return null; }
    }

    private static int? ReadEpoch(JsonElement root, string name) =>
        root.TryGetProperty(name, out var epoch) && epoch.ValueKind == JsonValueKind.Number &&
        epoch.TryGetInt32(out var revision) && revision >= 0 ? revision : null;

    private static bool TryNumber(JsonElement root, string name, out double value)
    {
        value = 0;
        return root.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number &&
            field.TryGetDouble(out value) && double.IsFinite(value);
    }
}

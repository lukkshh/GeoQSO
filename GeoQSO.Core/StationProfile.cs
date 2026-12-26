namespace GeoQSO.Core;

public sealed record StationProfile
{
    public string Callsign { get; init; } = "";
    public string OperatorName { get; init; } = "";
    public string Country { get; init; } = "";
    public string Qth { get; init; } = "";
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public string Grid { get; init; } = "";
    public int? CqZone { get; init; }
    public int? ItuZone { get; init; }
    public string Transceiver { get; init; } = "";
    public string Antenna { get; init; } = "";
    public double? Power { get; init; }
    public double? Frequency { get; init; }
    public string Mode { get; init; } = "";
    public string TimeZoneId { get; init; } = TimeZoneInfo.Local.Id;
    public bool UseMiles { get; init; }

    public GeoPoint? Location => GeoPoint.Create(Latitude, Longitude);
}

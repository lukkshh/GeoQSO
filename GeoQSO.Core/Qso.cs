namespace GeoQSO.Core;

public sealed record Qso
{
    public long Id { get; set; }
    public string Callsign { get; set; } = "";
    public string OperatorName { get; set; } = "";
    public string Country { get; set; } = "";
    public string EntityPrefix { get; set; } = "";
    public string Continent { get; set; } = "";
    public string FlagCode { get; set; } = "";
    public LocationSource LocationSource { get; set; }
    public LocationAccuracy LocationAccuracy { get; set; }
    public int? Dxcc { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime? EndUtc { get; set; }
    public double Frequency { get; set; }
    public string Band { get; set; } = "";
    public string Mode { get; set; } = "SSB";
    public string RstSent { get; set; } = "";
    public string RstReceived { get; set; } = "";
    public double? Power { get; set; }
    public string Grid { get; set; } = "";
    public double? StationLatitude { get; set; }
    public double? StationLongitude { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? Distance { get; set; }
    public double? Bearing { get; set; }
    public int? CqZone { get; set; }
    public int? ItuZone { get; set; }
    public string Qth { get; set; } = "";
    public string Comments { get; set; } = "";
    public bool QslSent { get; set; }
    public bool QslReceived { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

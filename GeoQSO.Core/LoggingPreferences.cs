namespace GeoQSO.Core;

public sealed record LoggingPreferences
{
    public DesktopLayout Desktop { get; init; } = new();
    public MapPreferences Map { get; init; } = new();
    public StationProfile Station { get; init; } = new();
    public bool StationSetupSeen { get; init; }
    public string DirectoryProvider { get; init; } = "Offline";
    public string DirectoryUsername { get; init; } = "";
    public string ProtectedDirectorySecret { get; init; } = "";
    public const string DefaultTheme = "Light";
    public string Theme { get; init; } = DefaultTheme;
    public string Language { get; init; } = "ka-GE";
    public bool QuickLogging { get; init; }
    public bool ShowLocalTime { get; init; }
    public string DigitalReport { get; init; } = "";
    public double LastFrequency { get; init; }
    public string LastMode { get; init; } = "SSB";
    public double? LastPower { get; init; }

    public string ReportFor(string mode) => mode.Trim().ToUpperInvariant() switch
    {
        "SSB" or "USB" or "LSB" or "AM" or "FM" or "DV" or "DIGITALVOICE" => "59",
        "CW" or "RTTY" or "PSK31" => "599",
        _ => DigitalReport
    };

    public Qso CreateDraft()
    {
        var frequency = LastFrequency > 0 ? LastFrequency : Station.Frequency ?? 0;
        var mode = LastFrequency == 0 && Station.Mode.Length > 0 ? Station.Mode : LastMode;
        var report = ReportFor(mode);
        return new Qso
        {
            Frequency = frequency, Band = QsoRules.BandFor(frequency), Mode = mode,
            Power = LastPower ?? Station.Power, RstSent = report, RstReceived = report
        };
    }

    public LoggingPreferences Remember(Qso contact) => this with
    {
        LastFrequency = contact.Frequency, LastMode = contact.Mode, LastPower = contact.Power
    };
}

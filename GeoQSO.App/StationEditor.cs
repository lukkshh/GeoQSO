using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoQSO.Core;

namespace GeoQSO.App;

public sealed partial class StationEditor : ObservableObject
{
    [ObservableProperty] private string callsign = "";
    [ObservableProperty] private string operatorName = "";
    [ObservableProperty] private string country = "";
    [ObservableProperty] private string qth = "";
    [ObservableProperty] private string latitude = "";
    [ObservableProperty] private string longitude = "";
    [ObservableProperty] private string grid = "";
    [ObservableProperty] private string cqZone = "";
    [ObservableProperty] private string ituZone = "";
    [ObservableProperty] private string transceiver = "";
    [ObservableProperty] private string antenna = "";
    [ObservableProperty] private string power = "";
    [ObservableProperty] private string frequency = "";
    [ObservableProperty] private string mode = "";
    [ObservableProperty] private string timeZoneId = TimeZoneInfo.Local.Id;
    [ObservableProperty] private bool useMiles;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Error))] private string errorKey = "";
    public string Error => Localization.Text(ErrorKey);
    internal void RefreshLanguage() => OnPropertyChanged(nameof(Error));

    private bool loading;
    private bool preferGrid;

    public IReadOnlyList<TimeZoneInfo> TimeZones { get; } = TimeZoneInfo.GetSystemTimeZones();
    public IReadOnlyList<string> Countries { get; } = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
        .Select(culture => new RegionInfo(culture.Name).EnglishName)
        .Distinct(StringComparer.Ordinal)
        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    partial void OnGridChanged(string value) { if (!loading) preferGrid = true; }
    partial void OnLatitudeChanged(string value) { if (!loading) preferGrid = false; }
    partial void OnLongitudeChanged(string value) { if (!loading) preferGrid = false; }

    public void Load(StationProfile station)
    {
        loading = true;
        Callsign = station.Callsign;
        OperatorName = station.OperatorName;
        Country = station.Country;
        Qth = station.Qth;
        Latitude = Format(station.Latitude);
        Longitude = Format(station.Longitude);
        Grid = station.Grid;
        CqZone = station.CqZone?.ToString(CultureInfo.InvariantCulture) ?? "";
        ItuZone = station.ItuZone?.ToString(CultureInfo.InvariantCulture) ?? "";
        Transceiver = station.Transceiver;
        Antenna = station.Antenna;
        Power = Format(station.Power);
        Frequency = Format(station.Frequency);
        Mode = station.Mode;
        TimeZoneId = TimeZones.Any(z => z.Id == station.TimeZoneId) ? station.TimeZoneId : TimeZoneInfo.Local.Id;
        UseMiles = station.UseMiles;
        ErrorKey = "";
        preferGrid = false;
        loading = false;
    }

    [RelayCommand]
    private void GridToCoordinates()
    {
        if (Maidenhead.Decode(Grid) is not { } point)
        {
            ErrorKey = "StationLocationInvalid";
            return;
        }
        loading = true;
        Latitude = Format(point.Latitude);
        Longitude = Format(point.Longitude);
        loading = false;
        ErrorKey = "";
    }

    [RelayCommand]
    private void CoordinatesToGrid()
    {
        if (!TryPoint(out var location) || location is not { } point)
        {
            ErrorKey = "StationLocationInvalid";
            return;
        }
        loading = true;
        Grid = Maidenhead.Encode(point);
        loading = false;
        preferGrid = false;
        ErrorKey = "";
    }

    public StationProfile? Build()
    {
        var call = RadioInput.NormalizeCallsign(Callsign);
        var gridText = Grid.Trim().ToUpperInvariant();
        var gridPoint = Maidenhead.Decode(gridText);
        if (call.Length > 0 && !RadioInput.IsCallsign(call))
            return Invalid("CallInvalid");
        if (!TryPoint(out var point) || gridText.Length > 0 && !gridPoint.HasValue)
            return Invalid("StationLocationInvalid");
        if (gridPoint.HasValue && (preferGrid || !point.HasValue))
            point = gridPoint;
        else if (point.HasValue && (gridText.Length == 0 ||
                 Maidenhead.Encode(point.Value, gridText.Length) != gridText))
            gridText = Maidenhead.Encode(point.Value);
        if (!OptionalDecimal(Power, out var power) || power is < 0 or > 1_000_000 ||
            !OptionalDecimal(Frequency, out var frequency) ||
            frequency.HasValue && QsoRules.BandFor(frequency.Value).Length == 0 ||
            !OptionalZone(CqZone, 40, out var cqZone) || !OptionalZone(ItuZone, 90, out var ituZone) ||
            Mode.Trim().Length > 24)
            return Invalid("StationDefaultsInvalid");
        ErrorKey = "";
        return new StationProfile
        {
            Callsign = call, OperatorName = OperatorName.Trim(), Country = Country.Trim(), Qth = Qth.Trim(),
            Latitude = point?.Latitude, Longitude = point?.Longitude, Grid = gridText, CqZone = cqZone,
            ItuZone = ituZone, Transceiver = Transceiver.Trim(), Antenna = Antenna.Trim(), Power = power,
            Frequency = frequency, Mode = Mode.Trim().ToUpperInvariant(),
            TimeZoneId = TimeZoneId, UseMiles = UseMiles
        };
    }

    private StationProfile? Invalid(string key)
    {
        ErrorKey = key;
        return null;
    }

    private bool TryPoint(out GeoPoint? point)
    {
        point = null;
        if (!OptionalDecimal(Latitude, out var lat) || !OptionalDecimal(Longitude, out var lon))
            return false;
        point = GeoPoint.Create(lat, lon);
        return point.HasValue || lat is null && lon is null;
    }

    private static bool OptionalDecimal(string text, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!RadioInput.TryDecimal(text, out var parsed)) return false;
        value = parsed;
        return true;
    }

    private static bool OptionalZone(string text, int limit, out int? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!int.TryParse(text, out var zone) || zone < 1 || zone > limit) return false;
        result = zone;
        return true;
    }

    private static string Format(double? value) => value?.ToString("G", CultureInfo.InvariantCulture) ?? "";
}

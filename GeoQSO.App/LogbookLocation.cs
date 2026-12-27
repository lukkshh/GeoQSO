using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using GeoQSO.Core;
using Serilog;

namespace GeoQSO.App;

public partial class LogbookViewModel
{
    private CallsignEntity? currentEntity;
    private GeoPoint? directoryPoint;
    private string directoryName = "";
    private string directoryQth = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DirectoryStatus))] private string directoryStatusKey = "";
    public string DirectoryStatus => Text(DirectoryStatusKey);
    private bool lookupPending;
    private bool loadingLocation;
    private bool changedLocation;
    private string lastLookupCall = "";

    [ObservableProperty] private string remoteLatitude = "";
    [ObservableProperty] private string remoteLongitude = "";
    [ObservableProperty] private string remoteGrid = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LocationError))] private string locationErrorKey = "";
    public string LocationError => Text(LocationErrorKey);

    public string CountryName => currentEntity is { } entity && entity.Country == Draft.Country
        ? entity.DisplayName(preferences.Language) : Draft.Country;
    public int? RemoteDxcc { get => Draft.Dxcc; set { Draft.Dxcc = value; NotifyLocation(); } }
    public int? RemoteCqZone { get => Draft.CqZone; set { Draft.CqZone = value; NotifyLocation(); } }
    public int? RemoteItuZone { get => Draft.ItuZone; set { Draft.ItuZone = value; NotifyLocation(); } }
    public string RemoteFlagCode => Draft.FlagCode;
    public string EntityDetails => string.Join("  ·  ", new[]
    {
        Draft.Dxcc is { } code ? $"DXCC {code}" : Draft.EntityPrefix,
        Draft.Continent,
        Draft.CqZone is { } cq ? $"CQ {cq}" : "",
        Draft.ItuZone is { } itu ? $"ITU {itu}" : ""
    }.Where(text => text.Length > 0));
    public string DistanceText => Draft.Distance is { } distance
        ? preferences.Station.UseMiles ? $"{distance / 1.609344:N0} {Text("MilesSymbol")}" :
          $"{distance:N0} {Text("KilometersSymbol")}" : Text("Unavailable");
    public string BearingText => Draft.Bearing is { } bearing
        ? $"{Math.Round(bearing) % 360:N0}° {Text($"Direction{RadioPath.CardinalIndex(bearing)}")}" : Text("Unavailable");
    public string LocationSummary => Draft.LocationSource switch
    {
        LocationSource.CountryApproximation => Text("ApproximateLocation"),
        LocationSource.GridLocator => Text("Grid"),
        LocationSource.Manual => Text("ManualLocation"),
        LocationSource.OnlineDirectory => Text("DirectoryLocation"),
        _ => ""
    };
    public string LookupMessage => Draft.Callsign.Length > 0 && !lookupPending &&
        Draft.Country.Length == 0 ? Text("CountryUnknown") : "";

    public string RemoteCountry
    {
        get => Draft.Country;
        set { Draft.Country = value; NotifyLocation(); }
    }

    private void LoadLocation(Qso contact)
    {
        loadingLocation = true;
        lastLookupCall = contact.Callsign;
        currentEntity = null;
        directoryPoint = contact.LocationSource == LocationSource.OnlineDirectory
            ? GeoPoint.Create(contact.Latitude, contact.Longitude) : null;
        directoryName = directoryQth = DirectoryStatusKey = "";
        lookupPending = false;
        changedLocation = false;
        RemoteLatitude = CoordinateText(contact.Latitude);
        RemoteLongitude = CoordinateText(contact.Longitude);
        RemoteGrid = contact.Grid;
        LocationErrorKey = "";
        loadingLocation = false;
        NotifyLocation();
    }

    private void CallsignLocationChanged(string call)
    {
        if (currentEntity is { } previous)
        {
            if (Draft.Country == previous.Country) Draft.Country = "";
            if (Draft.Dxcc == previous.Dxcc) Draft.Dxcc = null;
            if (Draft.CqZone == previous.CqZone) Draft.CqZone = null;
            if (Draft.ItuZone == previous.ItuZone) Draft.ItuZone = null;
        }
        else if (Draft.Id != 0 && Draft.EntityPrefix.Length != 0)
        {
            Draft.Country = "";
            Draft.Dxcc = null;
            Draft.CqZone = null;
            Draft.ItuZone = null;
        }
        if (Draft.OperatorName == directoryName) Draft.OperatorName = "";
        if (Draft.Qth == directoryQth) Draft.Qth = "";
        directoryName = directoryQth = DirectoryStatusKey = "";
        directoryPoint = null;
        currentEntity = null;
        Draft.EntityPrefix = Draft.FlagCode = Draft.Continent = "";
        if (Draft.LocationSource is LocationSource.CountryApproximation or LocationSource.OnlineDirectory)
        {
            Draft.LocationSource = LocationSource.Unknown;
            SetCoordinates(null);
        }
        lookupPending = RadioInput.IsCallsign(call);
        changedLocation = true;
        RefreshLocation();
    }

    private void ResolveCurrentCall(string call)
    {
        if (call != Draft.Callsign || !lookupPending || call == lastLookupCall) return;
        lookupPending = false;
        lastLookupCall = call;
        try
        {
            currentEntity = lookup.Resolve(call);
            if (currentEntity is { } entity)
            {
                if (Draft.Country.Length == 0) Draft.Country = entity.Country;
                Draft.Dxcc ??= entity.Dxcc;
                Draft.CqZone ??= entity.CqZone;
                Draft.ItuZone ??= entity.ItuZone;
                Draft.EntityPrefix = entity.Prefix;
                Draft.FlagCode = entity.FlagCode;
                Draft.Continent = entity.Continent;
            }
        }
        catch (Exception failure)
        {
            Log.Error(failure, "Offline callsign lookup failed");
        }
        RefreshLocation();
    }

    partial void OnRemoteLatitudeChanged(string value) => ManualCoordinateChanged();
    partial void OnRemoteLongitudeChanged(string value) => ManualCoordinateChanged();

    private void ManualCoordinateChanged()
    {
        if (loadingLocation) return;
        changedLocation = true;
        Draft.LocationSource = RemoteLatitude.Length == 0 && RemoteLongitude.Length == 0
            ? LocationSource.Unknown : LocationSource.Manual;
        RefreshLocation();
    }

    partial void OnRemoteGridChanged(string value)
    {
        if (loadingLocation) return;
        changedLocation = true;
        Draft.Grid = value.Trim().ToUpperInvariant();
        if (Draft.LocationSource != LocationSource.Manual)
        {
            Draft.LocationSource = LocationSource.Unknown;
            RefreshLocation();
        }
    }

    private void RefreshLocation()
    {
        GeoPoint? destination;
        if (Draft.LocationSource == LocationSource.Manual)
        {
            destination = RadioInput.TryDecimal(RemoteLatitude, out var lat) &&
                RadioInput.TryDecimal(RemoteLongitude, out var lon) ? GeoPoint.Create(lat, lon) : null;
            LocationErrorKey = destination.HasValue ? "" : "StationLocationInvalid";
            Draft.Latitude = destination?.Latitude;
            Draft.Longitude = destination?.Longitude;
        }
        else
        {
            var gridPoint = Maidenhead.Decode(Draft.Grid);
            destination = gridPoint ?? directoryPoint ?? currentEntity?.Location;
            Draft.LocationSource = gridPoint.HasValue ? LocationSource.GridLocator :
                directoryPoint.HasValue ? LocationSource.OnlineDirectory :
                destination.HasValue ? LocationSource.CountryApproximation : LocationSource.Unknown;
            LocationErrorKey = Draft.Grid.Length > 0 && !gridPoint.HasValue ? "StationLocationInvalid" : "";
            SetCoordinates(destination);
        }
        var path = RadioPath.Between(preferences.Station.Location, destination);
        Draft.Distance = path?.Kilometers;
        Draft.Bearing = path?.Bearing;
        NotifyLocation();
    }

    private void SetCoordinates(GeoPoint? point)
    {
        loadingLocation = true;
        Draft.Latitude = point?.Latitude;
        Draft.Longitude = point?.Longitude;
        RemoteLatitude = CoordinateText(Draft.Latitude);
        RemoteLongitude = CoordinateText(Draft.Longitude);
        loadingLocation = false;
    }

    public string RemoteOperator { get => Draft.OperatorName; set => Draft.OperatorName = value; }
    public string RemoteQth { get => Draft.Qth; set => Draft.Qth = value; }

    private async Task ApplyDirectoryAsync(Qso original, LoggingPreferences settings, CancellationToken token)
    {
        if (settings.DirectoryProvider == "Offline") return;
        var call = original.Callsign;
        try
        {
            var result = await directoryLookup.FindAsync(call, settings, token);
            if (token.IsCancellationRequested || original != Draft || Draft.Callsign != call ||
                settings.DirectoryProvider != preferences.DirectoryProvider ||
                settings.DirectoryUsername != preferences.DirectoryUsername ||
                settings.ProtectedDirectorySecret != preferences.ProtectedDirectorySecret || result is null ||
                RadioInput.NormalizeCallsign(result.Callsign) != call)
                return;
            if (Draft.OperatorName.Length == 0)
                Draft.OperatorName = directoryName = result.Name;
            if (Draft.Qth.Length == 0)
                Draft.Qth = directoryQth = result.Qth;
            directoryPoint = result.Location ?? Maidenhead.Decode(result.Grid);
            RefreshLocation();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            Log.Warning("Directory lookup failed with {FailureType}", error.GetType().Name);
            if (!token.IsCancellationRequested && original == Draft && Draft.Callsign == call)
                DirectoryStatusKey = "DirectoryUnavailable";
        }
    }

    private void NotifyLocation()
    {
        OnPropertyChanged(nameof(CountryName));
        OnPropertyChanged(nameof(RemoteFlagCode));
        OnPropertyChanged(nameof(EntityDetails));
        OnPropertyChanged(nameof(DistanceText));
        OnPropertyChanged(nameof(BearingText));
        OnPropertyChanged(nameof(LocationSummary));
        OnPropertyChanged(nameof(LookupMessage));
        OnPropertyChanged(nameof(RemoteCountry));
        OnPropertyChanged(nameof(RemoteOperator));
        OnPropertyChanged(nameof(RemoteQth));
        OnPropertyChanged(nameof(RemoteDxcc));
        OnPropertyChanged(nameof(RemoteCqZone));
        OnPropertyChanged(nameof(RemoteItuZone));
    }

    private static string CoordinateText(double? value) => value?.ToString("G", CultureInfo.InvariantCulture) ?? "";
}

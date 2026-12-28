using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoQSO.Core;
using GeoQSO.Infrastructure;

namespace GeoQSO.App;

public partial class LogbookViewModel
{
    [ObservableProperty] private MapPreferences mapOptions = new();
    private readonly QsoSelection selection = new();
    private readonly MapMeasurement measurement = new();
    private CancellationTokenSource? elevationRequest;
    [ObservableProperty] private bool fullMap;
    [ObservableProperty] private bool pickingStation;
    [ObservableProperty] private string pickLatitude = "";
    [ObservableProperty] private string pickLongitude = "";
    [ObservableProperty] private string pickGrid = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PickError))] private string pickErrorKey = "";
    public string PickError => Text(PickErrorKey);
    [ObservableProperty] private string mapTileTemplate = "";
    [ObservableProperty] private string mapTileCredit = "";
    private StationLocationSelection? locationSelection;
    private int pageBeforeFullMap;
    private GeoPoint? lastMapCenter;
    private double lastMapZoom;
    private bool updatingPick;
    private bool gridWasEdited;
    public string WebProfileFolder => System.IO.Path.Combine(store.DirectoryPath,"WebView2");
    public StationProfile MapStation => preferences.Station;
    public bool NoMapStation => preferences.Station.Location is null;
    public GeoPoint? PickerPoint => locationSelection?.Point;
    public bool MapIsDark => GeoTheme.IsDark;
    public Qso? Selected => selection.Contact;
    public int MapSelectionEpoch => selection.MapEpoch;
    public bool IsMeasuring => measurement.Active;
    public bool IsMeasuringDistance => measurement.Origin.HasValue;
    public bool IsMeasuringElevation => measurement.IsElevation;
    public int MeasurementEpoch => measurement.Epoch;
    public MeasuredDistance? MeasurementResult => measurement.Result;
    public GeoPoint? ElevationPoint => measurement.ElevationPoint;
    public double? MeasuredElevationMeters { get; private set; }
    public bool ElevationLoading => elevationRequest is not null;
    public ContactFilter MapFilter => new(Search, Country, Band, Mode, From, To);
    public string MapLayer { get => MapOptions.Layer; set => ChangeMap(options => options with { Layer = value }); }
    public string MapContacts { get => MapOptions.Contacts; set => ChangeMap(options => options with { Contacts = value }); }
    public bool MapAutoCenter { get => MapOptions.AutoCenter; set => ChangeMap(options => options with { AutoCenter = value }); }
    public bool MapShowLines { get => MapOptions.ShowLines; set => ChangeMap(options => options with { ShowLines = value }); }
    public bool MapGrayline
    {
        get => MapOptions.Grayline;
        set
        {
            if (value == MapGrayline) return;
            MapOptions = MapOptions with { Grayline = value };
            preferences = preferences with { Map = WithMapViewport(MapOptions) };
            _ = GuardAsync(() => PersistPreferencesAsync(preferences));
        }
    }
    public bool MapCluster { get => MapOptions.Cluster; set => ChangeMap(options => options with { Cluster = value }); }
    public bool MapSyncSearch { get => MapOptions.SyncSearch; set => ChangeMap(options => options with { SyncSearch = value }); }
    public event Action? FocusMapSearch;
    public event Action? MapConfigurationChanged;

    partial void OnMapOptionsChanged(MapPreferences value)
    {
        OnPropertyChanged(nameof(MapLayer));
        OnPropertyChanged(nameof(MapContacts));
        OnPropertyChanged(nameof(MapAutoCenter));
        OnPropertyChanged(nameof(MapShowLines));
        OnPropertyChanged(nameof(MapGrayline));
        OnPropertyChanged(nameof(MapCluster));
        OnPropertyChanged(nameof(MapSyncSearch));
    }

    partial void OnFullMapChanged(bool value) => OnPropertyChanged(nameof(SidebarWidth));
    partial void OnPickingStationChanged(bool value)
    {
        MeasureDistanceCommand.NotifyCanExecuteChanged();
        MeasureElevationCommand.NotifyCanExecuteChanged();
    }
    partial void OnPickLatitudeChanged(string value) { if (!updatingPick) gridWasEdited = false; }
    partial void OnPickLongitudeChanged(string value) { if (!updatingPick) gridWasEdited = false; }
    partial void OnPickGridChanged(string value) { if (!updatingPick) gridWasEdited = true; }

    private void ChangeMap(Func<MapPreferences, MapPreferences> update)
    {
        var next = update(MapOptions);
        if (next == MapOptions) return;
        if (next.Layer is not ("Auto" or "Osm" or "Outline" or "Custom") ||
            next.Contacts is not ("Current" or "Selected" or "Filtered" or "All")) return;
        if (next.Layer == "Custom" && !MapPreferences.IsCustomTileTemplate(next.CustomTileUrl))
        {
            StatusKey = "MapCustomInvalid";
            OnPropertyChanged(nameof(MapLayer));
            return;
        }
        MapOptions = next;
        preferences = preferences with { Map = WithMapViewport(next) };
        MapConfigurationChanged?.Invoke();
        _ = GuardAsync(() => PersistPreferencesAsync(preferences));
    }

    public void RememberMapViewport(GeoPoint center, double zoom)
    {
        lastMapCenter = center;
        lastMapZoom = zoom;
        preferences = preferences with { Map = MapOptions with { Center = center, Zoom = zoom } };
        _ = GuardAsync(() => PersistPreferencesAsync(preferences));
    }

    public MapPreferences WithMapViewport(MapPreferences options) => lastMapCenter is { } center
        ? options with { Center = center, Zoom = lastMapZoom } : options;

    [RelayCommand]
    private void SaveMapProvider()
    {
        var template = MapTileTemplate.Trim();
        var credit = MapTileCredit.Trim();
        if (!MapPreferences.IsCustomTileTemplate(template) || credit.Length is < 1 or > 240)
        {
            StatusKey = "MapCustomInvalid";
            return;
        }
        ChangeMap(options => options with { CustomTileUrl = template, CustomAttribution = credit, Layer = "Custom" });
        StatusKey = "PreferencesSaved";
    }

    [RelayCommand]
    private void OpenStationSettings()
    {
        FullMap = false;
        Page = 3;
    }

    [RelayCommand]
    private void ToggleFullMap()
    {
        if (PickingStation) return;
        if (FullMap)
        {
            FullMap = false;
            Page = pageBeforeFullMap;
        }
        else
        {
            pageBeforeFullMap = Page;
            FullMap = true;
            Page = 4;
        }
    }

    public void ClearMapSelection() => SelectContact(null);

    public void SelectContact(Qso? contact)
    {
        if (selection.Select(contact)) NotifySelectionChanged();
    }

    public void ToggleContactRow(Qso contact)
    {
        if (selection.ToggleRow(contact)) NotifySelectionChanged();
    }

    public void SelectFromMap(Qso? contact, int epoch)
    {
        if (selection.SelectFromMap(contact, epoch)) NotifySelectionChanged();
    }

    private void NotifySelectionChanged()
    {
        if (Selected is not null) StopMeasuring();
        OnPropertyChanged(nameof(Selected));
        EditCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void StartStationPicker()
    {
        StopMeasuring();
        locationSelection = new StationLocationSelection(preferences.Station);
        PickingStation = true;
        ShowPickFields();
        Page = 4;
    }

    private bool CanMeasureMap() => !PickingStation;

    [RelayCommand(CanExecute = nameof(CanMeasureMap))]
    private void MeasureDistance()
    {
        if (IsMeasuringDistance)
        {
            StopMeasuring();
            return;
        }
        if (MapStation.Location is not { } station)
        {
            StatusKey = "MapMeasureStationRequired";
            OnPropertyChanged(nameof(IsMeasuringDistance));
            return;
        }
        StopMeasuring();
        measurement.Start(station);
        BeginMapMeasurement();
    }

    [RelayCommand(CanExecute = nameof(CanMeasureMap))]
    private void MeasureElevation()
    {
        if (IsMeasuringElevation)
        {
            StopMeasuring();
            return;
        }
        StopMeasuring();
        measurement.StartElevation();
        BeginMapMeasurement();
    }

    private void BeginMapMeasurement()
    {
        if (StatusKey == "MapMeasureStationRequired") StatusKey = "";
        ClearMapSelection();
        NotifyMeasurementMode();
    }

    public void SetMeasurementDestination(GeoPoint point, int epoch)
    {
        if (!IsMeasuringElevation)
        {
            if (measurement.Move(point, epoch)) OnPropertyChanged(nameof(MeasurementResult));
            return;
        }
        if (!measurement.SelectElevationPoint(point, epoch)) return;
        var previous = elevationRequest;
        MeasuredElevationMeters = null;
        var request = elevationRequest = new CancellationTokenSource();
        previous?.Cancel();
        OnPropertyChanged(nameof(MeasurementResult));
        _ = LoadElevationAsync(point, request);
    }

    private async Task LoadElevationAsync(GeoPoint point, CancellationTokenSource request)
    {
        using (request)
        {
            double? meters;
            try
            {
                meters = await elevationService.GetElevationAsync(point, request.Token);
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested)
            {
                return;
            }

            // The map can accept another click in the same measurement session.
            if (elevationRequest != request) return;
            elevationRequest = null;
            MeasuredElevationMeters = meters;
            OnPropertyChanged(nameof(MeasurementResult));
        }
    }

    public void StopMeasuring(int? epoch = null)
    {
        if (!measurement.Stop(epoch)) return;
        var request = elevationRequest;
        elevationRequest = null;
        request?.Cancel();
        MeasuredElevationMeters = null;
        NotifyMeasurementMode();
    }

    private void NotifyMeasurementMode()
    {
        OnPropertyChanged(nameof(IsMeasuringDistance));
        OnPropertyChanged(nameof(IsMeasuringElevation));
        OnPropertyChanged(nameof(MeasurementResult));
    }

    public void UpdateStationPreview(GeoPoint point)
    {
        if (!PickingStation || locationSelection is null) return;
        locationSelection.Preview(point);
        ShowPickFields();
        OnPropertyChanged(nameof(PickerPoint));
    }

    [RelayCommand]
    private void PreviewStationPoint()
    {
        if (locationSelection?.Preview(PickLatitude, PickLongitude, PickGrid, gridWasEdited) != true)
        {
            PickErrorKey = "StationLocationInvalid";
            return;
        }
        ShowPickFields();
        OnPropertyChanged(nameof(PickerPoint));
    }

    [RelayCommand]
    private async Task ConfirmStationPointAsync()
    {
        if (!PickingStation || locationSelection is null ||
            !locationSelection.Preview(PickLatitude, PickLongitude, PickGrid, gridWasEdited))
        {
            PickErrorKey = "StationLocationInvalid";
            return;
        }
        var station = locationSelection.Confirm();
        var next = preferences with { Station = station, StationSetupSeen = true };
        await GuardAsync(async () =>
        {
            await PersistPreferencesAsync(next);
            preferences = preferences with { Station = station, StationSetupSeen = true };
            Station.Latitude = station.Latitude?.ToString("G", CultureInfo.InvariantCulture) ?? "";
            Station.Longitude = station.Longitude?.ToString("G", CultureInfo.InvariantCulture) ?? "";
            Station.Grid = station.Grid;
            OnPropertyChanged(nameof(MapStation));
            OnPropertyChanged(nameof(NoMapStation));
            OnPropertyChanged(nameof(NeedsStationLocation));
            if (Draft.Id == 0 || changedLocation) RefreshLocation();
            CloseStationPicker();
            StatusKey = "PreferencesSaved";
        });
    }

    [RelayCommand]
    private void CancelStationPicker() => CloseStationPicker();

    private void CloseStationPicker()
    {
        locationSelection = null;
        PickingStation = false;
        Page = 3;
    }

    private void ShowPickFields()
    {
        updatingPick = true;
        PickLatitude = locationSelection?.Point?.Latitude.ToString("G", CultureInfo.InvariantCulture) ?? "";
        PickLongitude = locationSelection?.Point?.Longitude.ToString("G", CultureInfo.InvariantCulture) ?? "";
        PickGrid = locationSelection?.Grid ?? "";
        PickErrorKey = "";
        gridWasEdited = false;
        updatingPick = false;
    }

    public Task<IReadOnlyList<Qso>> QueryMapAsync(ContactFilter filter, CancellationToken token) =>
        contactSearch.MappedAsync(filter, token);

    public void OpenFromMap(Qso contact)
    {
        if (Busy || !CanDiscard()) return;
        FullMap = false;
        LoadDraft(contact with { });
        StatusKey = "";
        Page = 1;
        FocusCallsign?.Invoke();
    }
}

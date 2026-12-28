using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GeoQSO.Core;
using GeoQSO.Infrastructure;
using Microsoft.Web.WebView2.Core;
using Serilog;

namespace GeoQSO.App;

public partial class WorldMapView : System.Windows.Controls.UserControl, IDisposable
{
    private const string Host = "geoqso-map.example";
    private const string PageAddress = "https://" + Host + "/index.html";
    private const int BatchSize = 450;
    private static readonly string[] LabelKeys =
    [
        "WorldMap", "MyStation", "Country", "OperatorName", "Qth", "Dxcc", "CqZone", "ItuZone",
        "Grid", "Transceiver", "Antenna", "MapCoordinates", "LocationSource", "MapAccuracy",
        "PathDistance", "MilesSymbol", "KilometersSymbol", "BearingShort", "Frequency", "Edit",
        "MapElevation", "MapElevationLoading", "MapElevationUnavailable", "MetersSymbol",
        "StationLocation", "MapPickHelp", "Unknown", "CountryApproximation", "GridLocator",
        "OnlineDirectory", "Manual", "Unspecified", "EntityLevel", "GridCell", "ReportedCoordinates",
        "Previous", "Next", "MapSameLocation", "Close", "Direction0", "Direction1", "Direction2", "Direction3", "Direction4", "Direction5", "Direction6", "Direction7"
    ];

    private readonly LogbookViewModel model;
    private readonly DispatcherTimer update;
    private readonly DispatcherTimer viewportSave;
    private Dictionary<long, Qso> available = [];
    private CancellationTokenSource? history;
    private (ContactFilter Filter, int Revision, bool Show)? historyKey;
    private (GeoPoint Center, double Zoom)? viewport;
    private bool initializing;
    private bool ready;
    private bool disposed;
    private bool failed;
    private bool configurationDirty = true;
    private bool localizationDirty = true;
    private bool stateDirty = true;
    private bool selectionDirty = true;
    private bool measurementDirty = true;
    private Cursor? measurementCursor;
    private bool visible;
    private int revision;
    private int version;
    private int mappedCount;
    private int mapFeatures;
    private bool renderedDark;
    private bool tilesUnavailable;
    public bool BrowserHasFocus => Browser.IsKeyboardFocusWithin;

    public WorldMapView(LogbookViewModel model)
    {
        this.model = model;
        InitializeComponent();
        DataContext = model;
        update = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
        update.Tick += (_, _) => { update.Stop(); Render(); };
        viewportSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
        viewportSave.Tick += (_, _) => SaveViewport();
        model.PropertyChanged += ModelChanged;
        model.MapConfigurationChanged += ConfigurationChanged;
        GeoTheme.Changed += ConfigurationChanged;
        Localization.Changed += LanguageChanged;
        Loaded += async (_, _) =>
        {
            if (visible && !ready) await InitializeBrowserAsync();
            if (ready) Send(new { kind = "command", action = "resize" });
        };
        ShowStatus();
    }

    public async Task SetVisibleAsync(bool value)
    {
        visible = value;
        if (value && IsLoaded && !ready) await InitializeBrowserAsync();
        if (!value) SaveViewport();
        SendGrayline();
        if (ready && value)
        {
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            Send(new { kind = "command", action = "resize" });
            Schedule();
        }
    }

    private async Task InitializeBrowserAsync()
    {
        if (initializing || disposed || failed || Browser.CoreWebView2 is not null) return;
        initializing = true;
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: model.WebProfileFolder);
            if (disposed) return;
            await Browser.EnsureCoreWebView2Async(environment);
            if (disposed) return;
            var core = Browser.CoreWebView2 ?? throw new InvalidOperationException("WebView2 core unavailable.");
            var assets = Path.Combine(AppContext.BaseDirectory, "Map");
            core.SetVirtualHostNameToFolderMapping(Host, assets, CoreWebView2HostResourceAccessKind.Deny);
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.UserAgent += " GeoQSO/1.0";
            core.NavigationStarting += (_, e) => e.Cancel = e.Uri != PageAddress;
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
                CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += FilterRequest;
            core.WebMessageReceived += Receive;
            core.NavigationCompleted += (_, e) =>
            {
                if (!e.IsSuccess) { failed = true; ready = false; ShowStatus(); }
            };
            core.ProcessFailed += (_, _) =>
            {
                failed = true;
                ready = false;
                ShowStatus();
            };
            core.Navigate(PageAddress);
        }
        catch (Exception error)
        {
            Log.Warning(error, "Cannot initialize the embedded map");
            failed = true;
            ShowStatus();
        }
        finally { initializing = false; }
    }

    private void FilterRequest(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
        {
            if (uri.Host == Host && uri.IsDefaultPort) return;
            if (e.ResourceContext == CoreWebView2WebResourceContext.Image)
            {
                var options = model.MapOptions;
                if ((options.Layer is "Osm" or "Auto") &&
                    uri.Host == "tile.openstreetmap.org" && uri.IsDefaultPort) return;
                if (options.Layer == "Custom" && MapPreferences.IsCustomTileTemplate(options.CustomTileUrl) &&
                    Uri.TryCreate(options.CustomTileUrl.Replace("{z}", "0").Replace("{x}", "0").Replace("{y}", "0"),
                        UriKind.Absolute, out var provider) && provider.Authority == uri.Authority) return;
            }
        }
        e.Response = Browser.CoreWebView2.Environment.CreateWebResourceResponse(null, 403, "Forbidden", "");
    }

    private void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (disposed || e.Source != PageAddress || MapMessage.Parse(e.WebMessageAsJson) is not { } message) return;
        switch (message.Kind)
        {
            case "ready":
                ready = true;
                failed = false;
                localizationDirty = configurationDirty = stateDirty = selectionDirty = measurementDirty = true;
                historyKey = null;
                ShowStatus();
                Schedule();
                break;
            case "tilesUnavailable":
                tilesUnavailable = true;
                ShowStatus();
                break;
            case "tilesAvailable":
                tilesUnavailable = false;
                ShowStatus();
                break;
            case "appearance":
                renderedDark = message.Count == 1;
                ShowStatus();
                break;
            case "features":
                mapFeatures = message.Count ?? 0;
                ShowStatus();
                break;
            case "rendered":
                mappedCount = message.Count ?? 0;
                ShowStatus();
                break;
            case "viewport" when message.Point is { } point && message.Zoom is { } zoom:
                if (visible && !model.PickingStation)
                {
                    viewport = (point, zoom);
                    viewportSave.Stop();
                    viewportSave.Start();
                }
                break;
            case "pick" when visible && model.PickingStation && message.Point is { } chosen:
                model.UpdateStationPreview(chosen);
                break;
            case "measure" when visible && message.Point is { } destination && message.MeasurementEpoch is { } epoch:
                model.SetMeasurementDestination(destination, epoch);
                break;
            case "stopMeasurement" when visible && message.MeasurementEpoch is { } stopEpoch:
                model.StopMeasuring(stopEpoch);
                break;
            case "escapeSelection" when visible && message.SelectionEpoch == model.MapSelectionEpoch:
                if (model.IsMeasuring) model.StopMeasuring();
                else if (model.Selected is not null) model.SelectFromMap(null, model.MapSelectionEpoch);
                else if ((model.FullMap || model.PickingStation) && model.CancelCommand.CanExecute(null))
                    model.CancelCommand.Execute(null);
                break;
            case "select" or "open" when visible && !model.PickingStation && message.Id is { } id:
                var qso = model.Selected is { } current && current.Id == id ? current : available.GetValueOrDefault(id);
                if (qso is null && model.Draft.Id == id) qso = model.Draft;
                if (qso is not null)
                {
                    if (message.Kind == "open") model.OpenFromMap(qso);
                    else if (message.SelectionEpoch is { } selectionEpoch) model.SelectFromMap(qso, selectionEpoch);
                }
                break;
            case "link":
                var url = message.Link switch
                {
                    "osm" => "https://www.openstreetmap.org/copyright",
                    "naturalEarth" => "https://www.naturalearthdata.com/about/terms-of-use/",
                    "elevation" => "https://www.opentopodata.org/datasets/mapzen/",
                    _ => null
                };
                if (url is null) break;
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                catch (Exception error) { Log.Warning(error, "Could not open map attribution"); }
                break;
        }
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogbookViewModel.IsMeasuringElevation))
        {
            ShowStatus();
            return;
        }
        if (e.PropertyName == nameof(LogbookViewModel.MapGrayline))
        {
            SendGrayline();
            return;
        }
        if (e.PropertyName == nameof(LogbookViewModel.MeasurementResult))
        {
            measurementDirty = true;
            if (ready && visible && !disposed && (!configurationDirty || !model.IsMeasuring))
                RenderMeasurement();
            else
                Schedule();
            return;
        }
        if (e.PropertyName == nameof(LogbookViewModel.Selected))
        {
            selectionDirty = true;
            if (ready && visible && !disposed && (!configurationDirty || model.Selected is null))
                RenderSelection();
            else
                Schedule();
            return;
        }
        if (e.PropertyName == nameof(LogbookViewModel.Recent)) revision++;
        if (e.PropertyName is nameof(LogbookViewModel.PickingStation) or nameof(LogbookViewModel.MapStation))
            selectionDirty = true;
        if (e.PropertyName is nameof(LogbookViewModel.Draft) or nameof(LogbookViewModel.CountryName) or
            nameof(LogbookViewModel.PickerPoint) or
            nameof(LogbookViewModel.PickingStation) or nameof(LogbookViewModel.MapStation) or
            nameof(LogbookViewModel.CalculatedBand) or nameof(LogbookViewModel.OperatingMode))
            stateDirty = true;
        else if (e.PropertyName is not (nameof(LogbookViewModel.Rows) or nameof(LogbookViewModel.Recent))) return;
        Schedule();
    }

    private void SendGrayline()
    {
        if (ready && !disposed)
            Send(new { kind = "grayline", enabled = visible && model.MapGrayline });
    }

    private void ConfigurationChanged()
    {
        configurationDirty = stateDirty = selectionDirty = measurementDirty = true;
        ShowStatus();
        Schedule();
    }

    private void LanguageChanged()
    {
        localizationDirty = stateDirty = measurementDirty = true;
        ShowStatus();
        Schedule();
    }

    private void Schedule()
    {
        if (!ready || !visible || disposed) return;
        update.Stop();
        update.Start();
    }


    private void Render()
    {
        if (!ready || !visible || disposed) return;
        var options = model.WithMapViewport(model.MapOptions);
        if (localizationDirty)
        {
            localizationDirty = false;
            Send(new { kind = "localization", language = Localization.Culture.Name,
                labels = LabelKeys.ToDictionary(key => key, Localization.Text) });
        }
        if (configurationDirty)
        {
            configurationDirty = false;
            SendGrayline();
            Send(new
            {
                kind = "configuration", dark = model.MapIsDark, options = new
                {
                    options.Layer, options.AutoCenter, options.ShowLines, options.Cluster, options.Contacts,
                    options.Center, options.Zoom, options.CustomTileUrl, options.CustomAttribution, miles = model.MapStation.UseMiles
                }
            });
        }
        if (stateDirty)
        {
            stateDirty = false;
            var own = MapMarker.FromStation(model.MapStation);
            var draftOrigin = model.Draft.Id > 0
                ? GeoPoint.Create(model.Draft.StationLatitude, model.Draft.StationLongitude) : own?.Point;
            var live = MapMarker.FromContact(model.Draft, draftOrigin, live: model.Draft.Id == 0);
            if (live is not null) live = live with { Country = model.CountryName };
            Send(new { kind = "picker", active = model.PickingStation, point = model.PickerPoint });
            Send(new
            {
                kind = "state", own, live, path = GreatCircle.Trace(draftOrigin, live?.Point),
                allowFit = !model.PickingStation
            });
        }
        if (selectionDirty) RenderSelection();
        if (measurementDirty) RenderMeasurement();
        var empty = new ContactFilter("", "", "", "", null, null);
        var show = !model.PickingStation && options.Contacts is "All" or "Filtered";
        var filter = options.Contacts == "Filtered" && options.SyncSearch ? model.MapFilter : empty;
        var key = (filter, revision, show);
        if (historyKey != key)
        {
            historyKey = key;
            _ = RefreshHistoryAsync(filter, show);
        }
    }

    private void RenderSelection()
    {
        selectionDirty = false;
        var contact = model.Selected;
        var marker = contact is null ? null : MapMarker.FromContact(contact);
        var origin = GeoPoint.Create(contact?.StationLatitude, contact?.StationLongitude);
        Send(new
        {
            kind = "selection", selectionEpoch = model.MapSelectionEpoch, id = contact?.Id,
            marker, origin, path = GreatCircle.Trace(origin, marker?.Point)
        });
    }

    private void RenderMeasurement()
    {
        measurementDirty = false;
        Browser.Cursor = model.IsMeasuring
            ? measurementCursor ??= new Cursor(Path.Combine(AppContext.BaseDirectory, "Map", "measure-crosshair.cur"))
            : null;
        Browser.ForceCursor = model.IsMeasuring;
        Send(new
        {
            kind = "measurement", active = model.IsMeasuring,
            measurementEpoch = model.MeasurementEpoch, result = model.MeasurementResult,
            elevationPoint = model.ElevationPoint, elevationMeters = model.MeasuredElevationMeters,
            elevationLoading = model.ElevationLoading
        });
    }

    private async Task RefreshHistoryAsync(ContactFilter filter, bool show)
    {
        history?.Cancel();
        var request = history = new CancellationTokenSource();
        var batchVersion = ++version;
        available = [];
        mappedCount = 0;
        Send(new { kind = "reset", version = batchVersion });
        ShowStatus();
        try
        {
            if (!show) return;
            var snapshot = await Task.Run(async () =>
            {
                var contacts = await model.QueryMapAsync(filter, request.Token);
                request.Token.ThrowIfCancellationRequested();
                return (contacts.ToDictionary(q => q.Id),
                    contacts.Select(q => MapMarker.FromContact(q)).OfType<MapMarker>().ToArray());
            }, request.Token);
            if (request.IsCancellationRequested || disposed) return;
            available = snapshot.Item1;
            var markers = snapshot.Item2;
            for (var start = 0; start < markers.Length; start += BatchSize)
            {
                if (request.IsCancellationRequested || disposed) return;
                Send(new
                {
                    kind = "markers", version = batchVersion,
                    markers = markers.Skip(start).Take(BatchSize).ToArray(), last = start + BatchSize >= markers.Length
                });
                await Dispatcher.Yield(DispatcherPriority.Background);
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception error) { Log.Warning(error, "Could not load mapped QSO snapshots"); }
        finally
        {
            if (history == request) history = null;
            request.Dispose();
        }
    }

    public void FlushViewport() => SaveViewport();

    private void SaveViewport()
    {
        viewportSave.Stop();
        if (viewport is { } last)
        {
            viewport = null;
            model.RememberMapViewport(last.Center, last.Zoom);
        }
    }

    private void ShowStatus()
    {
        MapStatus.Text = Localization.Text(failed ? "MapRuntimeUnavailable" : !ready ? "MapLoading" :
            tilesUnavailable ? "MapTilesUnavailable" :
            model.NoMapStation && !model.IsMeasuringElevation ? "MapStationMissing" : "MapReady");
        var present = new List<string> { Localization.Text(renderedDark ? "Dark" : "Light") };
        if ((mapFeatures & 1) != 0) present.Add(Localization.Text("MyStation"));
        if ((mapFeatures & 2) != 0) present.Add(Localization.Text("MapCurrent"));
        if ((mapFeatures & 4) != 0) present.Add(Localization.Text("MapSelected"));
        if ((mapFeatures & 8) != 0) present.Add(Localization.Text("MapPaths"));
        System.Windows.Automation.AutomationProperties.SetHelpText(MapStatus, string.Join(" · ", present));
        MappedCount.Text = ready ? $"{Localization.Text("MapMappedCount")} {mappedCount.ToString("N0", Localization.Culture)}" : "";
        MapRetry.Visibility = failed || tilesUnavailable ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MapAction(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string action })
            Send(new { kind = "command", action });
    }

    private async void Retry(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2 is not null)
        {
            if (failed) { failed = false; Browser.CoreWebView2.Reload(); }
            else Send(new { kind = "command", action = "retry" });
        }
        else
        {
            failed = false;
            await InitializeBrowserAsync();
        }
    }

    private void Send<T>(T payload)
    {
        if (!ready || disposed || Browser.CoreWebView2 is not { Source: PageAddress } core) return;
        try { core.PostWebMessageAsJson(JsonSerializer.Serialize(payload, MapMessage.JsonOptions)); }
        catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Log.Warning(error, "Embedded map could not receive an update");
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        SaveViewport();
        disposed = true;
        update.Stop();
        history?.Cancel();
        model.PropertyChanged -= ModelChanged;
        model.StopMeasuring();
        model.MapConfigurationChanged -= ConfigurationChanged;
        GeoTheme.Changed -= ConfigurationChanged;
        Localization.Changed -= LanguageChanged;
        Browser.Dispose();
        measurementCursor?.Dispose();
    }
}

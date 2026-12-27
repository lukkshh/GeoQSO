using System.Diagnostics;
using System.Text.Json;
using GeoQSO.Core;
using GeoQSO.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace GeoQSO.Tests;

public sealed class WorldMapTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("{\"kind\":\"ready\"}", "ready")]
    [InlineData("{\"kind\":\"open\",\"id\":145}", "open")]
    [InlineData("{\"kind\":\"pick\",\"latitude\":41.72,\"longitude\":44.74}", "pick")]
    [InlineData("{\"kind\":\"viewport\",\"latitude\":90,\"longitude\":-180,\"zoom\":12}", "viewport")]
    public void ValidBridgeMessagesAreTyped(string json, string kind) =>
        Assert.Equal(kind, MapMessage.Parse(json)?.Kind);

    [Theory]
    [InlineData("{\"kind\":\"select\",\"id\":145,\"selectionEpoch\":7}")]
    [InlineData("{\"kind\":\"escapeSelection\",\"selectionEpoch\":7}")]
    public void SelectionMessagesCarryTheMapEpoch(string json) =>
        Assert.Equal(7, MapMessage.Parse(json)?.SelectionEpoch);

    [Fact]
    public void MeasurementClickCarriesAValidatedPointAndEpoch()
    {
        var message = Assert.IsType<MapMessage>(
            MapMessage.Parse("""{"kind":"measure","latitude":-12.5,"longitude":179,"measurementEpoch":3}"""));
        Assert.Equal(new GeoPoint(-12.5, 179), message.Point);
        Assert.Equal(3, message.MeasurementEpoch);
        Assert.Equal(3, MapMessage.Parse("""{"kind":"stopMeasurement","measurementEpoch":3}""")?.MeasurementEpoch);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("{\"kind\":42}")]
    [InlineData("{\"kind\":\"open\",\"id\":0}")]
    [InlineData("{\"kind\":\"open\",\"id\":9007199254740992}")]
    [InlineData("{\"kind\":\"select\",\"id\":145}")]
    [InlineData("{\"kind\":\"escapeSelection\",\"selectionEpoch\":-1}")]
    [InlineData("{\"kind\":\"escapeSelection\",\"selectionEpoch\":\"7\"}")]
    [InlineData("{\"kind\":\"measure\",\"latitude\":10,\"longitude\":20}")]
    [InlineData("{\"kind\":\"measure\",\"latitude\":10,\"longitude\":181,\"measurementEpoch\":3}")]
    [InlineData("{\"kind\":\"stopMeasurement\",\"measurementEpoch\":-1}")]
    [InlineData("{\"kind\":\"pick\",\"latitude\":91,\"longitude\":0}")]
    [InlineData("{\"kind\":\"pick\",\"latitude\":\"1\",\"longitude\":0}")]
    [InlineData("{\"kind\":\"viewport\",\"latitude\":0,\"longitude\":0,\"zoom\":500}")]
    [InlineData("{\"kind\":\"exec\",\"text\":\"alert(1)\"}")]
    [InlineData("{\"kind\":\"link\",\"link\":\"https://example.org/\"}")]
    public void MalformedOrUnauthorizedBridgeMessagesAreRejected(string json) =>
        Assert.Null(MapMessage.Parse(json));

    [Fact]
    public void MarkerJsonRoundTripsUntrustedTextAsDataAndRetainsAccuracy()
    {
        var contact = new Qso { Id = 17, Callsign = "K1ABC", OperatorName = "<img src=x onerror=alert(1)>",
            Latitude = 40, Longitude = -85, LocationSource = LocationSource.CountryApproximation,
            FlagCode = "us", Distance = 8821.23, Bearing = 299, Dxcc = 291 };
        var marker = Assert.IsType<MapMarker>(MapMarker.FromContact(contact));
        var json = JsonSerializer.Serialize(marker, MapMessage.JsonOptions);
        Assert.DoesNotContain("<img", json);
        Assert.Equal(marker, JsonSerializer.Deserialize<MapMarker>(json, MapMessage.JsonOptions));
        Assert.Equal("EntityLevel", marker.Accuracy);
        Assert.Equal("CountryApproximation", marker.Source);
        Assert.Equal(8821.23, marker.Distance);
    }

    [Fact]
    public void StationAndDraftMarkersDoNotInventLocationsOrMutateTheDraft()
    {
        var profile = new StationProfile { Callsign = "4L1ABC", Grid = "LN21", Latitude = 41.7, Longitude = 44.8 };
        var station = Assert.IsType<MapMarker>(MapMarker.FromStation(profile));
        Assert.Equal(new GeoPoint(41.7, 44.8), station.Point);
        Assert.Null(MapMarker.FromStation(profile with { Latitude = null }));
        var draft = new Qso { StartUtc = new DateTime(2026, 12, 26, 19, 0, 0, DateTimeKind.Utc), Callsign = "K1ABC" };
        Assert.Null(MapMarker.FromContact(draft));
        draft.Latitude = 37.5;
        draft.Longitude = -80;
        var before = draft with { };
        var marker = MapMarker.FromContact(draft, station.Point, live: true)!;
        Assert.True(marker.Distance > 8000);
        Assert.Equal(before, draft);
        Assert.Null(MapMarker.FromContact(draft, live: true)!.Distance);
    }

    [Fact]
    public void GreatCircleUnwrapsTheAntimeridianAndKeepsAPolarPathFinite()
    {
        var path = GreatCircle.Trace(new GeoPoint(54, 170), new GeoPoint(54, -170));
        Assert.Equal(170, path[0].Longitude);
        Assert.Equal(190, path[^1].Longitude);
        Assert.True(path.Max(p => p.Latitude) > 54);
        Assert.All(path.Zip(path.Skip(1)), segment => Assert.InRange(
            Math.Abs(segment.First.Longitude - segment.Second.Longitude), 0, 20));

        var polar = GreatCircle.Trace(new GeoPoint(82, -45), new GeoPoint(81, 135));
        Assert.True(polar.Max(p => p.Latitude) > 88);
        Assert.All(polar, point => Assert.InRange(point.Latitude, -90, 90));
        var antipodes = GreatCircle.Trace(new GeoPoint(0, 0), new GeoPoint(0, 180));
        Assert.True(antipodes.Count > 40);
        Assert.All(antipodes, point => Assert.True(double.IsFinite(point.Longitude)));
        Assert.Empty(GreatCircle.Trace(new GeoPoint(10, 12), new GeoPoint(10, 12)));
        Assert.Empty(GreatCircle.Trace(null, new GeoPoint(10, 12)));
    }

    [Fact]
    public void SelectionCanBePreviewedAndCancelledOrExplicitlyConfirmed()
    {
        var original = new StationProfile { Callsign = "4L1ABC", Latitude = 40, Longitude = 44 };
        var picker = new StationLocationSelection(original);
        picker.Preview(new GeoPoint(41.7, 44.8));
        Assert.Equal(original, picker.Cancel());
        Assert.NotEqual(original.Location, picker.Confirm().Location);
        Assert.Equal("4L1ABC", picker.Confirm().Callsign);
        Assert.False(picker.Preview("100", "200", "", useGrid: false));
        Assert.True(picker.Preview("", "", "LN21", useGrid: true));
        Assert.Equal(Maidenhead.Decode("LN21"), picker.Confirm().Location);
    }

    [Fact]
    public void PreferencesRoundTripViewportAndKeepOtherSettings()
    {
        var directory = Directory.CreateTempSubdirectory("GeoQSO-Map-");
        try
        {
            var store = new PreferencesStore(Path.Combine(directory.FullName,"preferences.json"));
            var preferences = new LoggingPreferences
            {
                Theme = "Light", Language = "ru-RU", LastMode = "CW", Map = new MapPreferences
                {
                    Layer = "Outline", Center = new GeoPoint(11.25,-124.9), Zoom = 6,
                    EditorWidth = 430, MapHeight = 355, AutoCenter = false, Cluster = false
                }
            };
            store.Write(preferences);
            var restored = store.Read();
            Assert.Equal(preferences with { Desktop = restored.Desktop }, restored);
            Assert.Equal(preferences.Map, (restored with { Theme = "Dark" }).Map);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("https://maps.example.org/{z}/{x}/{y}.png", true)]
    [InlineData("http://maps.example.org/{z}/{x}/{y}.png", false)]
    [InlineData("https://localhost/{z}/{x}/{y}.png", false)]
    [InlineData("https://maps.example.org/{y}.png", false)]
    [InlineData("https://name@maps.example.org/{z}/{x}/{y}.png", false)]
    public void CustomTilesRequireAnExplicitHttpsTemplate(string input, bool valid) =>
        Assert.Equal(valid, MapPreferences.IsCustomTileTemplate(input));

    [Theory]
    [InlineData(1000)]
    [InlineData(10000)]
    [InlineData(50000)]
    public async Task TemporaryLogbookSnapshotsUseSharedFiltersAndScale(int size)
    {
        var directory = Directory.CreateTempSubdirectory("GeoQSO-MapPerformance-");
        try
        {
            var database = new LogDatabase(Path.Combine(directory.FullName, "test.db"));
            await database.InitializeAsync();
            await using (var context = database.Open())
            {
                await context.Database.ExecuteSqlInterpolatedAsync($"""
                    WITH RECURSIVE seq(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM seq WHERE n < {size})
                    INSERT INTO Contacts (Callsign, OperatorName, Country, StartUtc, Frequency, Band, Mode, RstSent,
                        RstReceived, Grid, Qth, Comments, QslSent, QslReceived, Latitude, Longitude, CreatedAt, UpdatedAt)
                    SELECT 'K1PERF' || n, '', CASE WHEN n % 2 = 0 THEN 'Georgia' ELSE 'United States' END,
                        '2026-12-01 21:15:00', 14.074, '20m', 'FT8', '59', '59', '', '', '', 0, 0,
                        (n % 14000) / 100.0 - 70, (n % 35000) / 100.0 - 175, datetime(), datetime() FROM seq;
                    """);
            }

            var search = new ContactSearch(database);
            var filter = new ContactFilter("", "", "", "", null, null);
            var clock = Stopwatch.StartNew();
            var snapshots = await search.MappedAsync(filter, default);
            var markers = snapshots.Select(qso => MapMarker.FromContact(qso)).OfType<MapMarker>().ToArray();
            clock.Stop();
            output.WriteLine($"{size:N0} contacts: query and marker projection {clock.Elapsed.TotalMilliseconds:N0} ms");
            Assert.Equal(size, markers.Length);
            var filtered = filter with { Country = "georgia", Band = "20M", Mode = "ft8" };
            var mapped = await search.MappedAsync(filtered, default);
            var logbook = await search.FindAsync(filtered, 0, 20, nameof(Qso.StartUtc), false, default);
            Assert.Equal(size / 2, mapped.Count);
            Assert.Equal(mapped.Count, logbook.Count);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
    }
}

using System.Globalization;
using GeoQSO.Core;
using GeoQSO.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GeoQSO.Tests;

public sealed class Phase3Tests
{
    private static readonly CtyLookup Lookup = new();

    [Theory]
    [InlineData(" 4l1abc ", 75, "ge")]
    [InlineData("K1ABC", 291, "us")]
    [InlineData("EA8/K1ABC", 29, "es")]
    [InlineData("K1ABC/EA8/P", 29, "es")]
    [InlineData("K1ABC/P", 291, "us")]
    [InlineData("4L1W/FF", 75, "ge")]
    [InlineData("R3TT/UF6V", 75, "ge")]
    [InlineData("4U1A", 206, "at")]
    public void CallsignLookupUsesAliasesPrefixesAndTerritoryFlags(string input, int dxcc, string flag)
    {
        var match = Assert.IsType<CallsignEntity>(Lookup.Resolve(input));
        Assert.Equal(dxcc, match.Dxcc);
        Assert.Equal(flag, match.FlagCode);
        if (flag.Length > 0)
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "Flags", flag + ".png")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Q0QQQ")]
    [InlineData("K1ABC/MM")]
    [InlineData("K1ABC/AM")]
    public void UnknownOrNonLandCallHasNoInventedCoordinates(string call) =>
        Assert.Null(Lookup.Resolve(call));

    [Fact]
    public void CtyLongitudeAndLocalizedCountryNameAreCorrect()
    {
        var location = Lookup.Resolve("4L1ABC")!;
        Assert.Equal(new GeoPoint(42, 45), location.Location);
        Assert.Equal("საქართველო", location.DisplayName("ka-GE"));
        Assert.Equal(21, location.CqZone);
        Assert.Equal(29, location.ItuZone);
    }

    [Theory]
    [InlineData("JN", 45, 10)]
    [InlineData("JJ00", .5, 1)]
    [InlineData("JJ00AA", .02083333333333333, .04166666666666667)]
    public void MaidenheadDecodesCellCenterAndRoundTrips(string locator, double lat, double lon)
    {
        var point = Assert.IsType<GeoPoint>(Maidenhead.Decode(locator.ToLowerInvariant()));
        Assert.Equal(lat, point.Latitude, 9);
        Assert.Equal(lon, point.Longitude, 9);
        Assert.Equal(locator, Maidenhead.Encode(point, locator.Length));
    }

    [Fact]
    public void RadioPathHandlesMissingCoordinatesAndUndefinedBearing()
    {
        Assert.Null(GeoPoint.Create(91, 0));
        Assert.Null(Maidenhead.Decode("ZZ99"));
        Assert.Null(RadioPath.Between(null, new GeoPoint(0, 0)));
        var samePoint = Assert.IsType<RadioPath>(RadioPath.Between(new(42, 45), new(42, 45)));
        Assert.Equal(0, samePoint.Kilometers);
        Assert.Null(samePoint.Bearing);
    }

    [Theory]
    [InlineData(0, 1, 90)]
    [InlineData(0, -1, 270)]
    [InlineData(1, 0, 0)]
    public void DistanceAndInitialBearingFollowGreatCircle(double latitude, double longitude, double direction)
    {
        var path = Assert.IsType<RadioPath>(RadioPath.Between(new(0, 0), new(latitude, longitude)));
        Assert.Equal(111.195, path.Kilometers, 3);
        Assert.Equal(direction, path.Bearing!.Value, 6);
    }

    [Theory]
    [InlineData("ka-GE")]
    [InlineData("en-US")]
    [InlineData("ru-RU")]
    public void FrequencyAcceptsBothDecimalSeparatorsAndRejectsGrouping(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.True(RadioInput.TryDecimal("14.074", out var dot));
            Assert.True(RadioInput.TryDecimal("14,074", out var comma));
            Assert.Equal(14.074, dot);
            Assert.Equal(dot, comma);
            Assert.False(RadioInput.TryDecimal("1,234.56", out _));
            Assert.False(RadioInput.TryDecimal("NaN", out _));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void StationPreferencesRoundTripAndPreservePreviouslySavedSettings()
    {
        var folder = Directory.CreateTempSubdirectory("GeoQSO-station-");
        try
        {
            var path = Path.Combine(folder.FullName, "preferences.json");
            File.WriteAllText(path, """{"Language":"ru-RU","QuickLogging":true,"LastFrequency":7.074}""");
            var store = new PreferencesStore(path);
            var existing = store.Read();
            Assert.Null(existing.Station.Location);
            var station = new StationProfile
            {
                Callsign = "4L1ABC", OperatorName = "Giorgi", Qth = "Tbilisi", Country = "Georgia",
                Latitude = 41.716, Longitude = 44.78, Grid = "LN21JR", CqZone = 21, ItuZone = 29,
                Transceiver = "FT-920", Antenna = "Dipole", Power = 50, Frequency = 14.074, Mode = "CW",
                TimeZoneId = "Georgian Standard Time", UseMiles = true
            };
            store.Write(existing with { Station = station });
            var restored = store.Read();
            Assert.Equal(station, restored.Station);
            Assert.Equal("ru-RU", restored.Language);
            Assert.True(restored.QuickLogging);
            Assert.Equal(7.074, restored.CreateDraft().Frequency);
            Assert.Equal(14.074, new LoggingPreferences { Station = station }.CreateDraft().Frequency);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task MigrationPreservesExistingQsoAndStoresNewLocationSnapshot()
    {
        var folder = Directory.CreateTempSubdirectory("GeoQSO-migration-");
        try
        {
            var database = new LogDatabase(Path.Combine(folder.FullName, "log.db"));
            await using (var old = database.Open())
            {
                await old.Database.MigrateAsync("20261226000100_InitialLog");
                await old.Database.ExecuteSqlRawAsync("""
                    INSERT INTO Contacts (Callsign, OperatorName, Country, StartUtc, Frequency, Band, Mode,
                        RstSent, RstReceived, Grid, Qth, Comments, QslSent, QslReceived, CreatedAt, UpdatedAt)
                    VALUES ('K1OLD', '', '', '2026-12-26 23:00:00', 14.074, '20m', 'FT8',
                        '-10', '-08', '', '', 'old contact', 0, 0, '2026-12-26 23:00:00', '2026-12-26 23:00:00')
                    """);
            }
            await database.InitializeAsync();
            await using var db = database.Open();
            var historical = await db.Contacts.SingleAsync();
            Assert.Equal("K1OLD", historical.Callsign);
            Assert.Equal("old contact", historical.Comments);
            Assert.Equal(new DateTime(2026, 12, 26, 23, 0, 0, DateTimeKind.Utc), historical.StartUtc);
            Assert.Equal(LocationSource.Unknown, historical.LocationSource);
            var next = new Qso { Callsign = "4L1ABC", Mode = "CW", Frequency = 14.02, StartUtc = DateTime.UtcNow,
                Latitude = 42, Longitude = 45, LocationSource = LocationSource.CountryApproximation,
                EntityPrefix = "4L", Dxcc = 75, Country = "Georgia", FlagCode = "ge", Continent = "AS" };
            Assert.True(QsoRules.Normalize(next));
            db.Add(next);
            await db.SaveChangesAsync();
            await using var reopened = database.Open();
            var saved = await reopened.Contacts.SingleAsync(q => q.Callsign == "4L1ABC");
            Assert.Equal(next.LocationSource, saved.LocationSource);
            Assert.Equal(LocationAccuracy.EntityLevel, saved.LocationAccuracy);
            Assert.Equal((next.FlagCode, next.Latitude, next.Longitude), (saved.FlagCode, saved.Latitude, saved.Longitude));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            folder.Delete(recursive: true);
        }
    }
}


using GeoQSO.Core;

namespace GeoQSO.Tests;

public sealed class MapMeasurementTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(.001, .111195)]
    [InlineData(90, 10007.5572)]
    public void CalculatesGeographicDistancesFromStation(double longitude, double expectedKilometers)
    {
        var measurement = new MapMeasurement();
        var station = new GeoPoint(0, 0);
        var destination = new GeoPoint(0, longitude);

        Assert.True(measurement.Start(station));
        Assert.True(measurement.Move(destination, measurement.Epoch));
        var result = Assert.IsType<MeasuredDistance>(measurement.Result);
        Assert.Equal(expectedKilometers, result.Kilometers, 4);
        Assert.Equal(destination, result.Destination);
        if (longitude != 0)
        {
            Assert.Equal(station, result.Path[0]);
            Assert.Equal(destination, result.Path[^1]);
        }
        else Assert.Empty(result.Path);
    }

    [Fact]
    public void MeasuresAcrossTheDateLineWithoutWrappingThePathBackAroundTheWorld()
    {
        var measurement = new MapMeasurement();
        measurement.Start(new GeoPoint(0, 179));
        measurement.Move(new GeoPoint(0, -179), measurement.Epoch);

        var result = Assert.IsType<MeasuredDistance>(measurement.Result);
        Assert.Equal(222.3902, result.Kilometers, 4);
        Assert.Equal(-179, result.Destination.Longitude);
        Assert.Equal(181, result.Path[^1].Longitude);
        Assert.All(result.Path, point => Assert.InRange(point.Longitude, 179, 181));
    }

    [Fact]
    public void RequiresConfiguredStationAndKeepsOnlyLatestClick()
    {
        var measurement = new MapMeasurement();
        Assert.False(measurement.Start(null));
        Assert.False(measurement.Start(new GeoPoint(91, 45)));
        Assert.False(measurement.Move(new GeoPoint(0, 0), measurement.Epoch));
        Assert.Null(measurement.Result);

        var station = new GeoPoint(41.7, 44.8);
        Assert.True(measurement.Start(station));
        Assert.True(measurement.Move(new GeoPoint(40, 44), measurement.Epoch));
        var latest = new GeoPoint(-33.9, 151.2);
        Assert.True(measurement.Move(latest, measurement.Epoch));
        Assert.Equal(latest, measurement.Result?.Destination);
        Assert.Equal(station, measurement.Result?.Path[0]);
    }

    [Fact]
    public void PreviousClicksAndEscapeCannotAffectARestartedSession()
    {
        var measurement = new MapMeasurement();
        var station = new GeoPoint(40, -75);
        var destination = new GeoPoint(40, -74);
        measurement.Start(station);
        var firstEpoch = measurement.Epoch;
        measurement.Move(destination, firstEpoch);
        Assert.True(measurement.Stop(firstEpoch));
        Assert.Null(measurement.Result);
        Assert.False(measurement.Move(destination, firstEpoch));

        measurement.Start(station);
        Assert.False(measurement.Stop(firstEpoch));
        Assert.False(measurement.Move(destination, firstEpoch));
        Assert.True(measurement.Active);
        Assert.True(measurement.Move(destination, measurement.Epoch));
    }

    [Fact]
    public void ElevationSelectsOnlyTheLatestPointWithoutAStationOrDistance()
    {
        var measurement = new MapMeasurement();
        Assert.True(measurement.StartElevation());
        Assert.True(measurement.Active);
        Assert.True(measurement.IsElevation);
        Assert.Null(measurement.Origin);
        Assert.False(measurement.Start(new GeoPoint(41, 44)));
        Assert.False(measurement.Move(new GeoPoint(41, 45), measurement.Epoch));
        Assert.False(measurement.SelectElevationPoint(new GeoPoint(91, 44), measurement.Epoch));
        Assert.True(measurement.SelectElevationPoint(new GeoPoint(41, 45), measurement.Epoch));
        var latest = new GeoPoint(40, 43);
        Assert.True(measurement.SelectElevationPoint(latest, measurement.Epoch));
        Assert.Equal(latest, measurement.ElevationPoint);
        Assert.Null(measurement.Result);
    }

    [Fact]
    public void SwitchingModesOrStoppingInvalidatesPendingMapEvents()
    {
        var measurement = new MapMeasurement();
        var destination = new GeoPoint(41, 45);
        Assert.True(measurement.Start(new GeoPoint(41, 44)));
        var distanceEpoch = measurement.Epoch;
        Assert.False(measurement.StartElevation());
        Assert.True(measurement.Stop());
        Assert.True(measurement.StartElevation());
        var elevationEpoch = measurement.Epoch;
        Assert.False(measurement.SelectElevationPoint(destination, distanceEpoch));
        Assert.False(measurement.Stop(distanceEpoch));
        Assert.True(measurement.SelectElevationPoint(destination, elevationEpoch));
        Assert.True(measurement.Stop(elevationEpoch));
        Assert.Null(measurement.ElevationPoint);
        Assert.False(measurement.IsElevation);
        Assert.False(measurement.SelectElevationPoint(destination, elevationEpoch));
        Assert.True(measurement.Start(new GeoPoint(41, 44)));
        Assert.False(measurement.Move(destination, elevationEpoch));
        Assert.False(measurement.SelectElevationPoint(destination, measurement.Epoch));
    }
}

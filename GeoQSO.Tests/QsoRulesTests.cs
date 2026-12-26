using GeoQSO.Core;

namespace GeoQSO.Tests;

public sealed class QsoRulesTests
{
    [Theory]
    [InlineData(14.074, "20m")]
    [InlineData(7.3, "40m")]
    [InlineData(144.2, "2m")]
    [InlineData(12, "")]
    public void FrequencyResolvesToBand(double frequency, string band) =>
        Assert.Equal(band, QsoRules.BandFor(frequency));

    [Fact]
    public void NormalizesPortableCallAndPreservesUtcClockTime()
    {
        var time = new DateTime(2026, 12, 27, 0, 2, 3);
        var qso = new Qso { Callsign = " 4l/k1abc/p ", Mode = "ft8", Frequency = 14.074, StartUtc = time };
        Assert.True(QsoRules.Normalize(qso));
        Assert.Equal("4L/K1ABC/P", qso.Callsign);
        Assert.Equal("FT8", qso.Mode);
        Assert.Equal(time.Ticks, qso.StartUtc.Ticks);
        Assert.Equal(DateTimeKind.Utc, qso.StartUtc.Kind);
    }

    [Fact]
    public void RejectsInvalidCallFrequencyDateAndCoordinates()
    {
        var qso = new Qso { Callsign = "K1ABC", StartUtc = DateTime.UtcNow, Frequency = 14.074 };
        Assert.False(QsoRules.Normalize(qso with { Callsign = "K1 ABC" }));
        Assert.False(QsoRules.Normalize(qso with { Frequency = double.NaN }));
        Assert.False(QsoRules.Normalize(qso with { EndUtc = qso.StartUtc.AddSeconds(-1) }));
        Assert.False(QsoRules.Normalize(qso with { Latitude = 45 }));
        Assert.False(QsoRules.Normalize(qso with { Grid = "ZZ99" }));
    }
}

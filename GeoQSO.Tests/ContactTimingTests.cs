using GeoQSO.Core;
using GeoQSO.Infrastructure;

namespace GeoQSO.Tests;

public sealed class ContactTimingTests
{
    private static readonly DateTime Start = new(2026, 12, 26, 23, 59, 55, DateTimeKind.Utc);

    [Fact]
    public void AutomaticStartRemainsFixedAndFinishCapturesActualEndAcrossMidnight()
    {
        var clock = new TestClock(Start);
        var contact = new Qso();
        var timing = new ContactTiming(clock, contact);
        Assert.True(timing.IsRunning);
        Assert.Equal(Start, timing.DisplayStart);
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal(Start.AddSeconds(4), timing.DisplayEnd);
        contact.Callsign = "K1ABC";
        contact.Frequency = 14.074;
        clock.Advance(TimeSpan.FromSeconds(6));
        Assert.True(timing.Apply(contact));
        timing.Finish();
        Assert.False(timing.IsRunning);
        Assert.Equal(Start, contact.StartUtc);
        Assert.Equal(Start.AddSeconds(10), contact.EndUtc);
        Assert.Equal(TimeSpan.FromSeconds(10), ContactTiming.Duration(contact.StartUtc, contact.EndUtc));
    }

    [Fact]
    public void ManualTimesSurviveSavingAndRelockingRestoresAutomaticTimes()
    {
        var clock = new TestClock(Start);
        var contact = new Qso();
        var timing = new ContactTiming(clock, contact);
        Assert.True(timing.StartLocked);
        Assert.True(timing.EndLocked);
        timing.ToggleStart();
        timing.ToggleEnd();
        timing.Start = Start.AddMinutes(-5);
        timing.End = Start.AddMinutes(3);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(timing.Apply(contact));
        Assert.Equal(Start.AddMinutes(-5), contact.StartUtc);
        Assert.Equal(Start.AddMinutes(3), contact.EndUtc);
        timing.End = Start.AddMinutes(-6);
        Assert.False(timing.Apply(contact));
        timing.ToggleStart();
        timing.ToggleEnd();
        Assert.True(timing.Apply(contact));
        Assert.Equal(Start, contact.StartUtc);
        Assert.Equal(Start.AddMinutes(1), contact.EndUtc);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HistoricalTimesAreNeverReplacedByClock(bool hasEnd)
    {
        var recordedEnd = hasEnd ? Start.AddSeconds(20) : (DateTime?)null;
        var contact = new Qso { Id = 4, StartUtc = Start, EndUtc = recordedEnd };
        var timing = new ContactTiming(new TestClock(Start.AddDays(8)), contact);
        Assert.False(timing.IsRunning);
        timing.ToggleStart();
        timing.Start = Start.AddDays(1);
        timing.ToggleStart();
        Assert.True(timing.Apply(contact));
        Assert.Equal(Start, contact.StartUtc);
        Assert.Equal(recordedEnd, contact.EndUtc);
    }

    [Fact]
    public void QuickDraftStartsOnlyAfterExplicitBegin()
    {
        var clock = new TestClock(Start);
        var timing = new ContactTiming(clock, new Qso(), waiting: true);
        Assert.Null(timing.DisplayStart);
        Assert.Null(timing.DisplayEnd);
        Assert.False(timing.Apply(new Qso()));
        clock.Advance(TimeSpan.FromMinutes(10));
        timing.Begin();
        clock.Advance(TimeSpan.FromMinutes(1));
        timing.Begin();
        Assert.Equal(Start.AddMinutes(10), timing.DisplayStart);
    }

    [Fact]
    public void PreferencesPersistLanguageAndLastUsedValuesWithoutContactData()
    {
        var folder = Directory.CreateTempSubdirectory("GeoQSO-preferences-");
        try
        {
            var path = Path.Combine(folder.FullName, "preferences.json");
            var store = new PreferencesStore(path);
            Assert.Equal("ka-GE", store.Read().Language);
            store.Write(new LoggingPreferences
            {
                Language = "ru-RU", QuickLogging = true, ShowLocalTime = true, DigitalReport = "-08"
            }.Remember(new Qso { Callsign = "K1ABC", Mode = "FT8", Power = 20, Frequency = 14.074 }));
            var restored = new PreferencesStore(path).Read();
            Assert.Equal("ru-RU", restored.Language);
            Assert.True(restored.QuickLogging);
            Assert.True(restored.ShowLocalTime);
            var draft = restored.CreateDraft();
            Assert.Equal("", draft.Callsign);
            Assert.Equal("20m", draft.Band);
            Assert.Equal(14.074, draft.Frequency);
            Assert.Equal(20, draft.Power);
            Assert.Equal("FT8", draft.Mode);
            Assert.Equal("-08", draft.RstSent);
            Assert.Equal("-08", draft.RstReceived);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("LSB", "59")]
    [InlineData("CW", "599")]
    [InlineData("PSK31", "599")]
    [InlineData("FT4", "-10")]
    public void SignalReportsFollowMode(string mode, string expected) =>
        Assert.Equal(expected, new LoggingPreferences { DigitalReport = "-10" }.ReportFor(mode));

    private sealed class TestClock(DateTime initial) : TimeProvider
    {
        private DateTime now = initial;
        public override DateTimeOffset GetUtcNow() => new(now);
        public void Advance(TimeSpan interval) => now += interval;
    }
}

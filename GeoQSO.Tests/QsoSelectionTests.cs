using GeoQSO.Core;

namespace GeoQSO.Tests;

public sealed class QsoSelectionTests
{
    [Fact]
    public void RowClicksReplaceSelectionAndToggleBySavedIdAcrossSnapshots()
    {
        var selection = new QsoSelection();
        var first = new Qso { Id = 1, Callsign = "K1FIRST" };
        var second = new Qso { Id = 2, Callsign = "K1NEXT" };

        Assert.True(selection.ToggleRow(first));
        Assert.Same(first, selection.Contact);
        Assert.True(selection.ToggleRow(second));
        Assert.Same(second, selection.Contact);
        Assert.True(selection.ToggleRow(second with { Comments = "Reloaded row" }));
        Assert.Null(selection.Contact);
        Assert.True(selection.ToggleRow(first));
        Assert.Same(first, selection.Contact);
    }

    [Fact]
    public void DelayedMapRequestsCannotReplaceOrRestoreDesktopSelection()
    {
        var selection = new QsoSelection();
        var first = new Qso { Id = 1 };
        var second = new Qso { Id = 2 };
        var beforeTableClick = selection.MapEpoch;

        selection.Select(first);
        Assert.False(selection.SelectFromMap(second, beforeTableClick));
        Assert.False(selection.SelectFromMap(null, beforeTableClick));
        Assert.Same(first, selection.Contact);

        var beforeClear = selection.MapEpoch;
        selection.Select(null);
        Assert.False(selection.SelectFromMap(first, beforeClear));
        Assert.Null(selection.Contact);
    }

    [Fact]
    public void RapidMapSelectionsAreOrderedAndEscapeInvalidatesOlderRequests()
    {
        var selection = new QsoSelection();
        var first = new Qso { Id = 1 };
        var second = new Qso { Id = 2 };
        var epoch = selection.MapEpoch;

        Assert.True(selection.SelectFromMap(first, epoch));
        Assert.True(selection.SelectFromMap(second, epoch));
        Assert.Same(second, selection.Contact);
        Assert.True(selection.SelectFromMap(null, epoch));
        Assert.False(selection.SelectFromMap(first, epoch));
        Assert.Null(selection.Contact);
        Assert.True(selection.SelectFromMap(first, selection.MapEpoch));
    }
}

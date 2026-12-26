namespace GeoQSO.Core;

public sealed class StationLocationSelection(StationProfile original)
{
    public GeoPoint? Point { get; private set; } = original.Location;
    public string Grid => Point is { } point ? Maidenhead.Encode(point) : "";

    public bool Preview(string latitude, string longitude, string grid, bool useGrid)
    {
        var point = useGrid ? Maidenhead.Decode(grid) :
            RadioInput.TryDecimal(latitude, out var lat) && RadioInput.TryDecimal(longitude, out var lon)
                ? GeoPoint.Create(lat, lon) : null;
        if (point is null) return false;
        Point = point;
        return true;
    }

    public void Preview(GeoPoint point) => Point = GeoPoint.Create(point.Latitude, point.Longitude);

    public StationProfile Confirm() => Point is { } point
        ? original with { Latitude = point.Latitude, Longitude = point.Longitude, Grid = Grid } : original;

    public StationProfile Cancel() => original;
}

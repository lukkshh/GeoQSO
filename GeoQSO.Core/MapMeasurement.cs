namespace GeoQSO.Core;

public sealed record MeasuredDistance(GeoPoint Destination, double Kilometers, IReadOnlyList<GeoPoint> Path);

public sealed class MapMeasurement
{
    public GeoPoint? Origin { get; private set; }
    public bool Active => Origin.HasValue;
    public int Epoch { get; private set; }
    public MeasuredDistance? Result { get; private set; }

    public bool Start(GeoPoint? station)
    {
        if (Active || station is not { } point || GeoPoint.Create(point.Latitude, point.Longitude) is null)
            return false;
        Origin = point;
        Epoch++;
        return true;
    }

    public bool Move(GeoPoint destination, int epoch)
    {
        if (epoch != Epoch || Origin is not { } origin ||
            GeoPoint.Create(destination.Latitude, destination.Longitude) is not { } point ||
            RadioPath.Between(origin, point) is not { } distance)
            return false;
        Result = new(point, distance.Kilometers, GreatCircle.Trace(origin, point));
        return true;
    }

    public bool Stop(int? epoch = null)
    {
        if (!Active || (epoch.HasValue && epoch != Epoch)) return false;
        Origin = null;
        Result = null;
        Epoch++;
        return true;
    }
}

using System.Numerics;

namespace GeoQSO.Core;

public static class GreatCircle
{
    public static IReadOnlyList<GeoPoint> Trace(GeoPoint? origin, GeoPoint? destination)
    {
        if (origin is not { } from || destination is not { } to) return [];
        var a = Cartesian(from);
        var b = Cartesian(to);
        var dot = Math.Clamp((double)Vector3.Dot(a, b), -1, 1);
        var tangent = b - a * (float)dot;
        var length = tangent.Length();
        if (length < 1e-7 && dot > 0) return [];
        if (length < 1e-7)
        {
            // An antipodal pair has no unique initial bearing. Draw a deterministic great circle.
            tangent = Vector3.Cross(a, Math.Abs(a.Z) < .9 ? Vector3.UnitZ : Vector3.UnitY);
        }
        tangent = Vector3.Normalize(tangent);
        var angle = Math.Atan2(length, dot);
        var steps = Math.Clamp((int)Math.Ceiling(angle * 180 / Math.PI / 2), 2, 96);
        var path = new List<GeoPoint>(steps + 1) { from };
        var previousLongitude = from.Longitude;
        for (var step = 1; step <= steps; step++)
        {
            var fraction = angle * step / steps;
            var vector = a * (float)Math.Cos(fraction) + tangent * (float)Math.Sin(fraction);
            var latitude = step == steps ? to.Latitude :
                Math.Atan2(vector.Z, Math.Sqrt(vector.X * vector.X + vector.Y * vector.Y)) * 180 / Math.PI;
            var longitude = step == steps ? to.Longitude : Math.Atan2(vector.Y, vector.X) * 180 / Math.PI;
            longitude += Math.Round((previousLongitude - longitude) / 360) * 360;
            path.Add(new GeoPoint(latitude, longitude));
            previousLongitude = longitude;
        }
        return path;
    }

    private static Vector3 Cartesian(GeoPoint point)
    {
        var latitude = point.Latitude * Math.PI / 180;
        var longitude = point.Longitude * Math.PI / 180;
        return new((float)(Math.Cos(latitude) * Math.Cos(longitude)),
            (float)(Math.Cos(latitude) * Math.Sin(longitude)), (float)Math.Sin(latitude));
    }
}

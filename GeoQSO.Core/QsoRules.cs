using System.Text.RegularExpressions;

namespace GeoQSO.Core;

public static class QsoRules
{
    private static readonly (double Low, double High, string Name)[] Bands =
    [
        (.1357,.1378,"2190m"), (.472,.479,"630m"), (1.8,2,"160m"), (3.5,4,"80m"),
        (5.06,5.45,"60m"), (7,7.3,"40m"), (10.1,10.15,"30m"), (14,14.35,"20m"),
        (18.068,18.168,"17m"), (21,21.45,"15m"), (24.89,24.99,"12m"), (28,29.7,"10m"),
        (50,54,"6m"), (70,71,"4m"), (144,148,"2m"), (222,225,"1.25m"), (420,450,"70cm"),
        (902,928,"33cm"), (1240,1300,"23cm"), (2300,2450,"13cm"), (3300,3500,"9cm"),
        (5650,5925,"5cm"), (10000,10500,"3cm"), (24000,24250,"1.25cm"),
        (47000,47200,"6mm"), (75500,81000,"4mm"), (119980,120020,"2.5mm"),
        (142000,149000,"2mm"), (241000,250000,"1mm")
    ];

    public static string BandFor(double mhz) =>
        Bands.FirstOrDefault(b => mhz >= b.Low && mhz <= b.High).Name ?? "";

    public static bool Normalize(Qso q)
    {
        q.Callsign = RadioInput.NormalizeCallsign(q.Callsign);
        q.Mode = q.Mode.Trim().ToUpperInvariant();
        q.Country = q.Country.Trim();
        q.Grid = q.Grid.Trim().ToUpperInvariant();
        q.StartUtc = DateTime.SpecifyKind(q.StartUtc, DateTimeKind.Utc);
        if (q.EndUtc is { } end)
            q.EndUtc = DateTime.SpecifyKind(end, DateTimeKind.Utc);
        q.Band = BandFor(q.Frequency);
        q.LocationAccuracy = GeoPoint.Create(q.Latitude, q.Longitude) is null ? LocationAccuracy.Unspecified :
            q.LocationSource switch
            {
                LocationSource.CountryApproximation => LocationAccuracy.EntityLevel,
                LocationSource.GridLocator => LocationAccuracy.GridCell,
                LocationSource.OnlineDirectory or LocationSource.Manual => LocationAccuracy.ReportedCoordinates,
                _ => LocationAccuracy.Unspecified
            };
        return Regex.IsMatch(q.Callsign, "^(?=.*[A-Z])(?=.*[0-9])[A-Z0-9]+(/[A-Z0-9]+)*$")
            && q.Callsign.Length <= 32 && q.Mode.Length is > 0 and <= 24
            && q.StartUtc != default && (q.EndUtc is null || q.EndUtc >= q.StartUtc)
            && q.Band.Length > 0 && InRange(q.Power, 0, 1_000_000)
            && InRange(q.Latitude, -90, 90) && InRange(q.Longitude, -180, 180)
            && (q.Latitude is null) == (q.Longitude is null)
            && InRange(q.Distance, 0, 20100) && InRange(q.Bearing, 0, 359.999999)
            && (q.CqZone is null or >= 1 and <= 40) && (q.ItuZone is null or >= 1 and <= 90)
            && (q.Dxcc is null or > 0)
            && (q.Grid.Length == 0 || Maidenhead.Decode(q.Grid).HasValue)
            && q.RstSent.Length <= 12 && q.RstReceived.Length <= 12 && q.Comments.Length <= 10000;
    }

    private static bool InRange(double? number, double min, double max) =>
        number is null || number >= min && number <= max;
}

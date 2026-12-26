namespace GeoQSO.Core;

public sealed record CallsignEntity(string Prefix, int Dxcc, string Country, string Continent, int CqZone,
    int ItuZone, GeoPoint? Location, string FlagCode, string? GeorgianName, string? RussianName)
{
    public string DisplayName(string language) => language switch
    {
        "ka-GE" => GeorgianName ?? Country,
        "ru-RU" => RussianName ?? Country,
        _ => Country
    };
}

public interface ICallsignLookup
{
    CallsignEntity? Resolve(string callsign);
}

public enum LocationSource
{
    Unknown, CountryApproximation, GridLocator, OnlineDirectory, Manual
}

public enum LocationAccuracy
{
    Unspecified, EntityLevel, GridCell, ReportedCoordinates
}

namespace GeoQSO.Core;

public interface IElevationService
{
    /// <summary>Returns estimated meters above mean sea level, or null when unavailable.</summary>
    Task<double?> GetElevationAsync(GeoPoint point, CancellationToken cancellationToken = default);
}

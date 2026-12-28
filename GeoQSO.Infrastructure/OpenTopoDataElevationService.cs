using System.Net.Http;
using System.Text.Json;
using GeoQSO.Core;

namespace GeoQSO.Infrastructure;

public sealed class OpenTopoDataElevationService(HttpClient http, TimeProvider clock) : IElevationService, IDisposable
{
    private static readonly TimeSpan RequestInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DailyWindow = TimeSpan.FromDays(1);
    private readonly SemaphoreSlim requests = new(1);
    private readonly Queue<long> requestTimes = new();
    private readonly Dictionary<GeoPoint, double> cache = new();
    private readonly Queue<GeoPoint> cachedPoints = new();
    private long? lastRequest;

    public async Task<double?> GetElevationAsync(GeoPoint point, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (GeoPoint.Create(point.Latitude, point.Longitude) is null) return null;
        var key = new GeoPoint(Math.Round(point.Latitude, 5), Math.Round(point.Longitude, 5));
        using var timeout = new CancellationTokenSource(RequestTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var token = linked.Token;
        try
        {
            await requests.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (cache.TryGetValue(key, out var cached)) return cached;
                var now = clock.GetTimestamp();
                while (requestTimes.TryPeek(out var oldest) && clock.GetElapsedTime(oldest, now) >= DailyWindow)
                    requestTimes.Dequeue();
                if (requestTimes.Count >= 1000) return null;

                if (lastRequest is { } previous)
                {
                    var delay = RequestInterval - clock.GetElapsedTime(previous, now);
                    if (delay > TimeSpan.Zero) await Task.Delay(delay, clock, token).ConfigureAwait(false);
                }
                token.ThrowIfCancellationRequested();
                var started = clock.GetTimestamp();
                lastRequest = started;
                requestTimes.Enqueue(started);
                var elevation = await FetchAsync(key, token).ConfigureAwait(false);
                if (elevation is { } value)
                {
                    if (cache.Count >= 512) cache.Remove(cachedPoints.Dequeue());
                    cache[key] = value;
                    cachedPoints.Enqueue(key);
                }
                return elevation;
            }
            finally
            {
                requests.Release();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    private async Task<double?> FetchAsync(GeoPoint point, CancellationToken token)
    {
        var url = FormattableString.Invariant(
            $"https://api.opentopodata.org/v1/mapzen?locations={point.Latitude:F5},{point.Longitude:F5}");
        using var response = await http.GetAsync(url, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        await using var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: token).ConfigureAwait(false);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String ||
            status.GetString() != "OK" || !root.TryGetProperty("results", out var results) ||
            results.ValueKind != JsonValueKind.Array || results.GetArrayLength() != 1 ||
            results[0].ValueKind != JsonValueKind.Object ||
            !results[0].TryGetProperty("elevation", out var elevation) || elevation.ValueKind != JsonValueKind.Number ||
            !elevation.TryGetDouble(out var value) || !double.IsFinite(value))
            return null;
        return value;
    }

    public void Dispose() => http.Dispose();
}

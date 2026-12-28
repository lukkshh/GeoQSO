using System.Globalization;
using System.Net;
using GeoQSO.Core;
using GeoQSO.Infrastructure;

namespace GeoQSO.Tests;

public sealed class ElevationServiceTests
{
    private static readonly GeoPoint Point = new(41.715123, 44.827124);

    [Fact]
    public async Task QueriesOnlyTheRoundedPointAndCachesAValueBelowSeaLevel()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        try
        {
            var calls = 0;
            using var service = Create((request, _) =>
            {
                calls++;
                Assert.Equal("https://api.opentopodata.org/v1/mapzen?locations=41.71512,44.82712",
                    request.RequestUri?.AbsoluteUri);
                return Reply("""{"status":"OK","results":[{"elevation":-23.5}]}""");
            });
            Assert.Equal(-23.5, await service.GetElevationAsync(Point));
            Assert.Equal(-23.5, await service.GetElevationAsync(new(41.715121, 44.827121)));
            Assert.Equal(1, calls);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("""{"status":"OK","results":[{"elevation":null}]}""")]
    [InlineData("""{"status":"OK","results":[{"elevation":"123"}]}""")]
    [InlineData("""{"status":"OK","results":[]}""")]
    [InlineData("""{"status":"SERVER_ERROR"}""")]
    [InlineData("""{"status":"OK","results":[{"elevation":1e999}]}""")]
    [InlineData("broken JSON")]
    public async Task ReturnsUnavailableForMissingOrInvalidData(string body)
    {
        using var service = Create((_, _) => Reply(body));
        Assert.Null(await service.GetElevationAsync(Point));
    }

    [Fact]
    public async Task RetriesAFailedPointOnDemandWithoutCachingTheFailure()
    {
        var calls = 0;
        var clock = TimeProvider.System;
        long started = 0;
        using var service = Create((_, _) =>
        {
            if (++calls != 1)
            {
                Assert.True(clock.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(950));
                return Reply("""{"status":"OK","results":[{"elevation":0}]}""");
            }
            started = clock.GetTimestamp();
            return Reply("", HttpStatusCode.TooManyRequests);
        });
        Assert.Null(await service.GetElevationAsync(Point));
        Assert.Equal(0d, await service.GetElevationAsync(Point));
    }

    [Fact]
    public async Task ReturnsUnavailableWhenOffline()
    {
        using var service = Create((_, _) => throw new HttpRequestException());
        Assert.Null(await service.GetElevationAsync(Point));
    }

    [Fact]
    public async Task InvalidPointDoesNotCallTheProvider()
    {
        using var service = Create((_, _) => throw new InvalidOperationException("Unexpected request"));
        Assert.Null(await service.GetElevationAsync(new(double.NaN, 0)));
    }

    [Fact]
    public async Task CallerCancellationCancelsInFlightHttpWork()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var service = Create(async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("The request should have been cancelled");
        });
        using var cancel = new CancellationTokenSource();
        var pending = service.GetElevationAsync(Point, cancel.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task TimeoutReturnsUnavailable()
    {
        using var service = Create(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("The request should have timed out");
        });
        Assert.Null(await service.GetElevationAsync(Point).WaitAsync(TimeSpan.FromSeconds(10)));
    }

    private static OpenTopoDataElevationService Create(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new HttpClient(new TestHandler(send)), TimeProvider.System);

    private static Task<HttpResponseMessage> Reply(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });

    private sealed class TestHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}

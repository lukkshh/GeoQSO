using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using GeoQSO.Core;
using GeoQSO.Infrastructure;

namespace GeoQSO.App;

public sealed class DirectoryLookup : IDisposable
{
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(7), MaxResponseContentBufferSize = 256_000
    };
    private readonly SemaphoreSlim gate = new(1);
    private readonly Dictionary<string, DirectoryContact?> cache = new(StringComparer.Ordinal);
    private readonly HamQthDirectory hamQth;
    private readonly QrzDirectory qrz;
    private DateTimeOffset nextRequest;
    private (string Provider, string Username, string Secret) lastSettings;

    public DirectoryLookup()
    {
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GeoQSO/1.0");
        hamQth = new HamQthDirectory(http);
        qrz = new QrzDirectory(http);
    }

    public static string Protect(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        try { return Convert.ToBase64String(ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static string ReadSecret(string protectedText)
    {
        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedText), null, DataProtectionScope.CurrentUser);
        try { return Encoding.UTF8.GetString(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public async Task<DirectoryContact?> FindAsync(string call, LoggingPreferences settings, CancellationToken token)
    {
        if (settings.DirectoryProvider is not ("HamQTH" or "QRZ") || settings.ProtectedDirectorySecret.Length == 0)
            return null;
        await gate.WaitAsync(token);
        try
        {
            var currentSettings = (settings.DirectoryProvider, settings.DirectoryUsername, settings.ProtectedDirectorySecret);
            if (currentSettings != lastSettings)
            {
                qrz.Reset();
                cache.Clear();
                lastSettings = currentSettings;
            }
            if (cache.TryGetValue(call, out var known)) return known;
            var now = DateTimeOffset.UtcNow;
            if (now < nextRequest) return null;
            nextRequest = now.AddSeconds(2);
            ICallsignDirectory provider = settings.DirectoryProvider == "HamQTH" ? hamQth : qrz;
            var result = await provider.FindAsync(call, settings.DirectoryUsername,
                ReadSecret(settings.ProtectedDirectorySecret), token);
            if (cache.Count >= 256) cache.Clear();
            cache[call] = result;
            return result;
        }
        catch (DirectoryRejectedException error)
        {
            nextRequest = DateTimeOffset.UtcNow.Add(error.RetryAfter is { } retry && retry > TimeSpan.Zero
                ? retry : TimeSpan.FromSeconds(30));
            throw;
        }
        finally { gate.Release(); }
    }

    public void Dispose()
    {
        http.Dispose();
    }
}

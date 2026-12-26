using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using GeoQSO.Core;

namespace GeoQSO.Infrastructure;

public sealed record DirectoryContact(string Callsign, string Name, string Qth, GeoPoint? Location, string Grid);

public interface ICallsignDirectory
{
    Task<DirectoryContact?> FindAsync(string call, string username, string secret, CancellationToken token);
}

public sealed class DirectoryRejectedException(string reason, TimeSpan? retryAfter = null) : Exception(reason)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;

    public static void Check(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retry = response.Headers.RetryAfter;
            throw new DirectoryRejectedException("Directory rate limited",
                retry?.Delta ?? (retry?.Date is { } time ? time - DateTimeOffset.UtcNow : TimeSpan.FromMinutes(1)));
        }
        if (!response.IsSuccessStatusCode)
            throw new DirectoryRejectedException("Directory rejected request");
    }
}

public sealed class HamQthDirectory(HttpClient http) : ICallsignDirectory
{
    public async Task<DirectoryContact?> FindAsync(string call, string username, string secret, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://www.hamqth.com/api/v2/callbook/{Uri.EscapeDataString(call)}?app=GeoQSO");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var response = await http.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        DirectoryRejectedException.Check(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var data = document.RootElement;
        var location = data.TryGetProperty("location", out var point) ? point : default;
        return new DirectoryContact(String(data, "callsign"), String(data, "name"), String(data, "qth"),
            GeoPoint.Create(Number(location, "lat"), Number(location, "lon")), String(location, "grid"));
    }

    private static string String(JsonElement node, string key) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var property) &&
        property.ValueKind == JsonValueKind.String ? property.GetString() ?? "" : "";

    private static double? Number(JsonElement node, string key) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var property) &&
        property.ValueKind == JsonValueKind.Number && property.TryGetDouble(out var number) ? number : null;
}

public sealed class QrzDirectory(HttpClient http) : ICallsignDirectory
{
    private string? session;
    private string? sessionUsername;

    public void Reset()
    {
        session = null;
        sessionUsername = null;
    }

    public async Task<DirectoryContact?> FindAsync(string call, string username, string secret, CancellationToken token)
    {
        if (sessionUsername != username) Reset();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (session is null)
            {
                var login = await Request(new Dictionary<string, string>
                {
                    ["username"] = username, ["password"] = secret, ["agent"] = "GeoQSO/1.0"
                }, token);
                var loginStatus = Child(login, "Session");
                session = Field(loginStatus, "Key");
                if (session.Length == 0 || Field(loginStatus, "SubExp") == "non-subscriber")
                {
                    Reset();
                    throw new DirectoryRejectedException("QRZ callbook subscription or credentials unavailable");
                }
                sessionUsername = username;
            }
            var result = await Request(new Dictionary<string, string> { ["s"] = session, ["callsign"] = call }, token);
            var status = Child(result, "Session");
            if (Child(result, "Callsign") is { } contact)
            {
                var notice = Field(status, "Message");
                if (notice.Contains("subscription", StringComparison.OrdinalIgnoreCase))
                    throw new DirectoryRejectedException("QRZ callbook subscription required");
                return new DirectoryContact(Field(contact, "call"),
                    $"{Field(contact, "fname")} {Field(contact, "name")}".Trim(), Field(contact, "addr2"),
                    GeoPoint.Create(Number(contact, "lat"), Number(contact, "lon")), Field(contact, "grid"));
            }
            if (Field(status, "Error").Contains("not found", StringComparison.OrdinalIgnoreCase)) return null;
            if (Field(status, "Key").Length > 0) break;
            Reset();
        }
        throw new DirectoryRejectedException("QRZ callbook request unavailable");
    }

    private async Task<XElement> Request(Dictionary<string, string> fields, CancellationToken token)
    {
        using var content = new FormUrlEncodedContent(fields);
        using var response = await http.PostAsync("https://xmldata.qrz.com/xml/current/", content, token);
        DirectoryRejectedException.Check(response);
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 256_000
        });
        return (await XDocument.LoadAsync(reader, LoadOptions.None, token)).Root
            ?? throw new DirectoryRejectedException("QRZ response was empty");
    }

    private static XElement? Child(XElement? node, string key) =>
        node?.Elements().FirstOrDefault(element => element.Name.LocalName == key);
    private static string Field(XElement? node, string key) => Child(node, key)?.Value ?? "";
    private static double? Number(XElement node, string key) =>
        double.TryParse(Field(node, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
}

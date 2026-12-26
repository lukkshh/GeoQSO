using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using GeoQSO.Core;
using Microsoft.VisualBasic.FileIO;

namespace GeoQSO.Infrastructure;

public sealed partial class CtyLookup : ICallsignLookup
{
    private readonly Dictionary<string, CallsignEntity> exact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CallsignEntity> prefixes = new(StringComparer.Ordinal);
    private readonly int maximumPrefixLength;

    public CtyLookup()
    {
        var assembly = typeof(CtyLookup).Assembly;
        using var metadata = new StreamReader(Open(assembly, "entities.tsv"));
        var names = new Dictionary<string, string[]>(StringComparer.Ordinal);
        while (metadata.ReadLine() is { } line)
        {
            var columns = line.Split('\t');
            names.Add(columns[0], columns);
        }

        using var csv = new TextFieldParser(Open(assembly, "cty.csv"));
        csv.SetDelimiters(",");
        while (!csv.EndOfData)
        {
            var fields = csv.ReadFields()!;
            var primary = fields[0].TrimStart('*').ToUpperInvariant();
            names.TryGetValue(primary, out var local);
            var entity = new CallsignEntity(primary, Number(fields[2]), fields[1], fields[3],
                Number(fields[4]), Number(fields[5]), GeoPoint.Create(Decimal(fields[6]), -Decimal(fields[7])),
                local?[1] ?? "", Translation(local?[2]), Translation(local?[3]));
            if (!fields[0].StartsWith('*')) prefixes.TryAdd(primary, entity);
            foreach (var alias in fields[9].TrimEnd(';').Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var match = Alias().Match(alias);
                if (!match.Success) continue;
                var target = entity with
                {
                    CqZone = match.Groups["cq"].Success ? Number(match.Groups["cq"].Value) : entity.CqZone,
                    ItuZone = match.Groups["itu"].Success ? Number(match.Groups["itu"].Value) : entity.ItuZone
                };
                var dictionary = match.Groups["exact"].Success ? exact : prefixes;
                dictionary[match.Groups["call"].Value.ToUpperInvariant()] = target;
            }
        }
        maximumPrefixLength = prefixes.Keys.Max(prefix => prefix.Length);
    }

    public CallsignEntity? Resolve(string callsign)
    {
        var call = RadioInput.NormalizeCallsign(callsign);
        if (!RadioInput.IsCallsign(call)) return null;
        if (exact.TryGetValue(call, out var entity)) return entity;
        var parts = call.Split('/');
        if (parts.Length == 1) return LongestPrefix(call);
        if (parts[^1] is "MM" or "AM") return null;

        var meaningful = parts.Where(part => part is not ("P" or "M" or "QRP" or "QRPP" or "PORTABLE")).ToArray();
        if (meaningful.Length == 0) return null;
        var stripped = string.Join('/', meaningful);
        if (exact.TryGetValue(stripped, out entity)) return entity;
        if (prefixes.TryGetValue(stripped, out entity)) return entity;

        var home = meaningful.Where(RadioInput.IsCallsign).OrderByDescending(part => part.Length).FirstOrDefault();
        if (home is null) return null;
        foreach (var part in meaningful)
        {
            if (part != home && part.Length is >= 1 and <= 4 && prefixes.TryGetValue(part, out entity))
                return entity;
        }
        if (meaningful.Length == 2 && meaningful[1].Length == 1 && char.IsAsciiDigit(meaningful[1][0]))
        {
            var district = Array.FindIndex(home.ToCharArray(), char.IsAsciiDigit);
            if (district >= 0) return LongestPrefix(home[..district] + meaningful[1] + home[(district + 1)..]);
        }
        return exact.GetValueOrDefault(home) ?? LongestPrefix(home);
    }

    private CallsignEntity? LongestPrefix(string call)
    {
        for (var length = Math.Min(maximumPrefixLength, call.Length); length > 0; length--)
            if (prefixes.TryGetValue(call[..length], out var match)) return match;
        return null;
    }

    private static Stream Open(Assembly assembly, string name) =>
        assembly.GetManifestResourceStream($"GeoQSO.Infrastructure.Data.{name}")
        ?? throw new InvalidOperationException($"Missing bundled CTY asset {name}");

    private static int Number(string value) => int.Parse(value, CultureInfo.InvariantCulture);
    private static double Decimal(string value) => double.Parse(value, CultureInfo.InvariantCulture);
    private static string? Translation(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    [GeneratedRegex(@"^(?<exact>=)?(?<call>[A-Z0-9/]+)(?:\((?<cq>\d+)\)|\[(?<itu>\d+)\])*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Alias();
}

using System.Text.Json;
using GeoQSO.Core;

namespace GeoQSO.Infrastructure;

public sealed class PreferencesStore(string path)
{
    public string DirectoryPath => Path.GetDirectoryName(Path.GetFullPath(path))!;
    public bool Exists => File.Exists(path);

    public LoggingPreferences Read()
    {
        if (!Exists) return new();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonSerializer.Deserialize<LoggingPreferences>(stream) ?? new();
    }

    public void Write(LoggingPreferences settings)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings));
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    File.Move(temporary, path, overwrite: true);
                    break;
                }
                catch (Exception error) when (attempt < 4 && (error is IOException or UnauthorizedAccessException)
                    && (error.HResult & 0xffff) is 5 or 32 or 33)
                {
                    Thread.Sleep(30 * (attempt + 1));
                }
            }
        }
        finally { File.Delete(temporary); }
    }
}

using GeoQSO.Core;
using GeoQSO.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GeoQSO.Tests;

public sealed class DatabaseTests
{
    [Fact]
    public async Task MigrationAndReopenPreserveContacts()
    {
        using var folder = new TemporaryDirectory();
        var path = Path.Combine(folder.Path, "test.db");
        var database = new LogDatabase(path);
        await database.InitializeAsync();
        await using (var writer = database.Open())
        {
            writer.Add(new Qso { Callsign = "4L1AA", StartUtc = DateTime.UtcNow, Frequency = 14.074 });
            await writer.SaveChangesAsync();
        }
        await database.InitializeAsync();
        await using var reader = database.Open();
        Assert.Equal("4L1AA", (await reader.Contacts.SingleAsync()).Callsign);
    }

    [Fact]
    public async Task ContactsCanBeFilteredUpdatedAndDeletedAndDuplicatesAreRejected()
    {
        using var folder = new TemporaryDirectory();
        var database = new LogDatabase(Path.Combine(folder.Path, "test.db"));
        await database.InitializeAsync();
        var utc = new DateTime(2026, 12, 27, 0, 5, 0, DateTimeKind.Utc);
        await using var db = database.Open();
        var contact = new Qso { Callsign = "K1ABC", Country = "United States", Band = "20m",
            Mode = "FT8", Frequency = 14.074, StartUtc = utc, EndUtc = utc.AddMinutes(1) };
        db.AddRange(contact, contact with { Callsign = "K1DEF", StartUtc = utc.AddMinutes(2) },
            contact with { Callsign = "4L1AA", Mode = "CW" });
        await db.SaveChangesAsync();
        var start = utc.Date;
        var end = start.AddDays(1);
        var rows = await db.Contacts.AsNoTracking()
            .Where(q => q.Callsign.Contains("K1") && q.Country == "United States" &&
                q.Band == "20m" && q.Mode == "FT8" && q.StartUtc >= start && q.StartUtc < end)
            .OrderByDescending(q => q.StartUtc).ToListAsync();
        Assert.Equal(new[] { "K1DEF", "K1ABC" }, rows.Select(q => q.Callsign));
        Assert.Equal(DateTimeKind.Utc, rows[1].StartUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, rows[1].EndUtc!.Value.Kind);

        var duplicate = contact with { Id = 0 };
        db.Add(duplicate);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.Entry(duplicate).State = EntityState.Detached;

        contact.Comments = "Updated";
        await db.SaveChangesAsync();
        await using var reopened = database.Open();
        Assert.Equal("Updated", (await reopened.Contacts.SingleAsync(q => q.Id == contact.Id)).Comments);
        Assert.Equal(1, await reopened.Contacts.Where(q => q.Id == contact.Id).ExecuteDeleteAsync());
        Assert.False(await db.Contacts.AnyAsync(q => q.Id == contact.Id));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("GeoQSO-").FullName;

        public void Dispose()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(Path, recursive: true);
        }
    }
}

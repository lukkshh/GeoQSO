using GeoQSO.Core;
using GeoQSO.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GeoQSO.Tests;

public sealed class ContactSearchTests
{
    [Fact]
    public async Task FindsOlderContactsByEverySupportedFieldAndAppliesFiltersBeforePaging()
    {
        var folder = Directory.CreateTempSubdirectory("GeoQSO-search-");
        try
        {
            var database = new LogDatabase(Path.Combine(folder.FullName, "search.db"));
            await database.InitializeAsync();
            var date = new DateTime(2020, 1, 2, 16, 0, 0, DateTimeKind.Utc);
            await using (var db = database.Open())
            {
                db.Add(new Qso
                {
                    Callsign = "4L1OLDER", Country = "Georgia", OperatorName = "Георгий", Qth = "Тбилиси",
                    Frequency = 14.074, Band = "20m", Mode = "FT8", Grid = "LN21", Comments = "Older CONTEST",
                    StartUtc = date
                });
                for (var i = 0; i < 25; i++)
                    db.Add(new Qso { Callsign = $"K1NEW{i}", StartUtc = date.AddDays(1 + i),
                        Country = "United States", Frequency = 7.03, Band = "40m", Mode = "CW" });
                await db.SaveChangesAsync();
            }

            var search = new ContactSearch(database);
            var filter = new ContactFilter("", "", "", "", null, null);
            foreach (var term in new[] { "1old", "gEoRG", "ГЕОРГ", "бИЛИ", "14.074", "14,074", "20M", "ft8", "ln21", "contest" })
            {
                var match = await search.FindAsync(filter with { Text = term }, 0, 5, nameof(Qso.StartUtc), false, default);
                Assert.Equal(1, match.Count);
                Assert.Equal("4L1OLDER", Assert.Single(match.Contacts).Callsign);
            }
            var page = await search.FindAsync(filter with { Text = "k1new", Country = "states", Band = "40M",
                Mode = "cw", From = date.AddDays(1), To = date.AddDays(3) },
                1, 1, nameof(Qso.Callsign), false, default);
            Assert.Equal(3, page.Count);
            Assert.Equal("K1NEW1", Assert.Single(page.Contacts).Callsign);

            var byOperator = await search.FindAsync(filter, 0, 1, nameof(Qso.OperatorName), false, default);
            Assert.Equal("4L1OLDER", Assert.Single(byOperator.Contacts).Callsign);

            var empty = await search.FindAsync(filter with { Text = "%_" }, 0, 5, nameof(Qso.StartUtc), false, default);
            Assert.Empty(empty.Contacts);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            folder.Delete(recursive: true);
        }
    }
}

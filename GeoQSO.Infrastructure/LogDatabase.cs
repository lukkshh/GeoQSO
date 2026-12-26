using GeoQSO.Core;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GeoQSO.Infrastructure;

public sealed class LogDatabase(string path)
{
    public LogContext Open()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        connection.CreateFunction<string?, string, bool>("geoqso_contains",
            (value, term) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true, isDeterministic: true);
        return new LogContext(new DbContextOptionsBuilder<LogContext>()
            .UseSqlite(connection, contextOwnsConnection: true).Options);
    }

    public async Task InitializeAsync()
    {
        await using var db = Open();
        await db.Database.MigrateAsync();
    }
}

public sealed class LogContext(DbContextOptions<LogContext> options) : DbContext(options)
{
    public DbSet<Qso> Contacts => Set<Qso>();

    public static bool ContainsText(string? value, string term) =>
        value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDbFunction(typeof(LogContext).GetMethod(nameof(ContainsText))!).HasName("geoqso_contains");
        var contacts = model.Entity<Qso>();
        contacts.HasIndex(q => new { q.Callsign, q.StartUtc, q.Frequency, q.Mode }).IsUnique();
        contacts.HasIndex(q => q.StartUtc);
        contacts.Property(q => q.StartUtc).HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        contacts.Property(q => q.EndUtc).HasConversion(value => value, value => DateTime.SpecifyKind(value!.Value, DateTimeKind.Utc));
        contacts.Property(q => q.CreatedAt).HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        contacts.Property(q => q.UpdatedAt).HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }
}

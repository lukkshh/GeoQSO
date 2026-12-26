using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GeoQSO.Infrastructure;

[DbContext(typeof(LogContext))]
[Migration("20261226000300_ContactAccuracy")]
public sealed class ContactAccuracyMigration : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.AddColumn<int>("LocationAccuracy", "Contacts", nullable: false, defaultValue: 0);
        migration.Sql("""
            UPDATE Contacts
            SET LocationAccuracy = CASE LocationSource WHEN 1 THEN 1 WHEN 2 THEN 2 WHEN 3 THEN 3 WHEN 4 THEN 3 ELSE 0 END
            WHERE Latitude IS NOT NULL AND Longitude IS NOT NULL;
            """);
    }

    protected override void Down(MigrationBuilder migration) =>
        migration.DropColumn("LocationAccuracy", "Contacts");
}

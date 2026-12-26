using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GeoQSO.Infrastructure;

[DbContext(typeof(LogContext))]
[Migration("20261226000400_MapOrigin")]
public sealed class MapOriginMigration : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.AddColumn<double>("StationLatitude", "Contacts", nullable: true);
        migration.AddColumn<double>("StationLongitude", "Contacts", nullable: true);
    }

    protected override void Down(MigrationBuilder migration)
    {
        migration.DropColumn("StationLatitude", "Contacts");
        migration.DropColumn("StationLongitude", "Contacts");
    }
}

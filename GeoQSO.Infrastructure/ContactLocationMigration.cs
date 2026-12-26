using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GeoQSO.Infrastructure;

[DbContext(typeof(LogContext))]
[Migration("20261226000200_ContactLocation")]
public sealed class ContactLocationMigration : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.AddColumn<string>("EntityPrefix", "Contacts", nullable: false, defaultValue: "");
        migration.AddColumn<string>("Continent", "Contacts", nullable: false, defaultValue: "");
        migration.AddColumn<string>("FlagCode", "Contacts", nullable: false, defaultValue: "");
        migration.AddColumn<int>("LocationSource", "Contacts", nullable: false, defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migration)
    {
        migration.DropColumn("EntityPrefix", "Contacts");
        migration.DropColumn("Continent", "Contacts");
        migration.DropColumn("FlagCode", "Contacts");
        migration.DropColumn("LocationSource", "Contacts");
    }
}

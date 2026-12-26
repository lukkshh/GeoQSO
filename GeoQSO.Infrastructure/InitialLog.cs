using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GeoQSO.Infrastructure;

[DbContext(typeof(LogContext))]
[Migration("20261226000100_InitialLog")]
public sealed class InitialLog : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.Sql("""
            CREATE TABLE Contacts (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Callsign TEXT NOT NULL, OperatorName TEXT NOT NULL, Country TEXT NOT NULL,
                Dxcc INTEGER, StartUtc TEXT NOT NULL, EndUtc TEXT, Frequency REAL NOT NULL,
                Band TEXT NOT NULL, Mode TEXT NOT NULL, RstSent TEXT NOT NULL, RstReceived TEXT NOT NULL,
                Power REAL, Grid TEXT NOT NULL, Latitude REAL, Longitude REAL, Distance REAL,
                Bearing REAL, CqZone INTEGER, ItuZone INTEGER, Qth TEXT NOT NULL, Comments TEXT NOT NULL,
                QslSent INTEGER NOT NULL, QslReceived INTEGER NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IX_Contacts_Callsign_StartUtc_Frequency_Mode ON Contacts (Callsign, StartUtc, Frequency, Mode);
            CREATE INDEX IX_Contacts_StartUtc ON Contacts (StartUtc);
            """);
    }

    protected override void Down(MigrationBuilder migration) => migration.DropTable("Contacts");
}

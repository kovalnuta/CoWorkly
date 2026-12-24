using CoWorkly.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CoWorkly.Migrations;

// PostgreSQL-specific constraints. No changes to the EF entities or column mappings.
[DbContext(typeof(AppDbContext))]
[Migration("20261222000100_PreventOverlappingBookings")]
public class PreventOverlappingBookings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE EXTENSION IF NOT EXISTS btree_gist WITH SCHEMA public;
            ALTER TABLE "CoWorkly"."Bookings"
                ADD CONSTRAINT "CK_Bookings_PositiveDuration" CHECK ("StartTime" < "EndTime");
            ALTER TABLE "CoWorkly"."Bookings"
                ADD CONSTRAINT "EX_Bookings_SeatInterval" EXCLUDE USING gist
                ("SeatId" WITH =, tstzrange("StartTime", "EndTime", '[)') WITH &&);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Other tables may also depend on btree_gist.
        migrationBuilder.Sql("""
            ALTER TABLE "CoWorkly"."Bookings"
                DROP CONSTRAINT "EX_Bookings_SeatInterval",
                DROP CONSTRAINT "CK_Bookings_PositiveDuration";
            """);
    }
}

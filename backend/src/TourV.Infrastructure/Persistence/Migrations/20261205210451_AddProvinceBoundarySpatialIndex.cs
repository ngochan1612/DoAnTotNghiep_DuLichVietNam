using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TourV.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Spatial index on Provinces.Boundary: "which province is this point in" (Boundary.Contains(point)) runs on
    /// every check-in, place proposal, price report and OSM import. Same grid as IX_Places_Location.
    /// </summary>
    public partial class AddProvinceBoundarySpatialIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Provinces_Boundary' AND object_id = OBJECT_ID('Provinces')) " +
                "CREATE SPATIAL INDEX [IX_Provinces_Boundary] ON [Provinces]([Boundary]) USING GEOGRAPHY_AUTO_GRID;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Provinces_Boundary' AND object_id = OBJECT_ID('Provinces')) " +
                "DROP INDEX [IX_Provinces_Boundary] ON [Provinces];");
        }
    }
}

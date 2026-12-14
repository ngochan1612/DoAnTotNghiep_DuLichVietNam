using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TourV.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaceSearchAliases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SearchAliases",
                table: "Places",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SearchAliases",
                table: "Places");
        }
    }
}

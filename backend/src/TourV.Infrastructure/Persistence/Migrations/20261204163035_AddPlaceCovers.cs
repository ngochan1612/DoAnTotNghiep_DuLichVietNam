using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TourV.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaceCovers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CoverAttribution",
                table: "Places",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CoverImageUrl",
                table: "Places",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "CoverKind",
                table: "Places",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.AddColumn<string>(
                name: "CoverSourceUrl",
                table: "Places",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CoverAttribution",
                table: "Places");

            migrationBuilder.DropColumn(
                name: "CoverImageUrl",
                table: "Places");

            migrationBuilder.DropColumn(
                name: "CoverKind",
                table: "Places");

            migrationBuilder.DropColumn(
                name: "CoverSourceUrl",
                table: "Places");
        }
    }
}

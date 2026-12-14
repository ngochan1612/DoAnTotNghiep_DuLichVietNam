using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TourV.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPostItinerary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ItineraryId",
                table: "Posts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Posts_ItineraryId",
                table: "Posts",
                column: "ItineraryId");

            migrationBuilder.AddForeignKey(
                name: "FK_Posts_Itineraries_ItineraryId",
                table: "Posts",
                column: "ItineraryId",
                principalTable: "Itineraries",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Posts_Itineraries_ItineraryId",
                table: "Posts");

            migrationBuilder.DropIndex(
                name: "IX_Posts_ItineraryId",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "ItineraryId",
                table: "Posts");
        }
    }
}

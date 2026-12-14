using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TourV.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGroupExpensesAndOcrPrice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "OcrPrice",
                table: "PriceReports",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GroupExpenses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaidById = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    SpentOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    IsSettlement = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupExpenses", x => x.Id);
                    table.CheckConstraint("CK_GroupExpenses_Amount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_GroupExpenses_TripGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "TripGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupExpenses_Users_PaidById",
                        column: x => x.PaidById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "GroupExpenseShares",
                columns: table => new
                {
                    ExpenseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupExpenseShares", x => new { x.ExpenseId, x.UserId });
                    table.CheckConstraint("CK_GroupExpenseShares_Amount", "[Amount] >= 0");
                    table.ForeignKey(
                        name: "FK_GroupExpenseShares_GroupExpenses_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "GroupExpenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupExpenseShares_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_GroupExpenses_GroupId_SpentOn",
                table: "GroupExpenses",
                columns: new[] { "GroupId", "SpentOn" });

            migrationBuilder.CreateIndex(
                name: "IX_GroupExpenses_PaidById",
                table: "GroupExpenses",
                column: "PaidById");

            migrationBuilder.CreateIndex(
                name: "IX_GroupExpenseShares_UserId",
                table: "GroupExpenseShares",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GroupExpenseShares");

            migrationBuilder.DropTable(
                name: "GroupExpenses");

            migrationBuilder.DropColumn(
                name: "OcrPrice",
                table: "PriceReports");
        }
    }
}

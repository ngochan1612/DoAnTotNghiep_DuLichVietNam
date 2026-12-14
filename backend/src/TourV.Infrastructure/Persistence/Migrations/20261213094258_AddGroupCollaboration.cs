using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TourV.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGroupCollaboration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "MeetupAt",
                table: "TripGroups",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MeetupNote",
                table: "TripGroups",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MeetupPlaceId",
                table: "TripGroups",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MeetupTitle",
                table: "TripGroups",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GroupChecklistItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    AssigneeUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDone = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupChecklistItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GroupChecklistItems_TripGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "TripGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupChecklistItems_Users_AssigneeUserId",
                        column: x => x.AssigneeUserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_GroupChecklistItems_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "GroupMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IsPinned = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GroupMessages_TripGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "TripGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupMessages_Users_AuthorId",
                        column: x => x.AuthorId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "GroupPolls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Question = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupPolls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GroupPolls_TripGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "TripGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupPolls_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "GroupPollOptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PollId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Order = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupPollOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GroupPollOptions_GroupPolls_PollId",
                        column: x => x.PollId,
                        principalTable: "GroupPolls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GroupPollVotes",
                columns: table => new
                {
                    PollId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GroupPollVotes", x => new { x.PollId, x.UserId });
                    table.ForeignKey(
                        name: "FK_GroupPollVotes_GroupPollOptions_OptionId",
                        column: x => x.OptionId,
                        principalTable: "GroupPollOptions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_GroupPollVotes_GroupPolls_PollId",
                        column: x => x.PollId,
                        principalTable: "GroupPolls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GroupPollVotes_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_TripGroups_MeetupPlaceId",
                table: "TripGroups",
                column: "MeetupPlaceId");

            migrationBuilder.CreateIndex(
                name: "IX_GroupChecklistItems_AssigneeUserId",
                table: "GroupChecklistItems",
                column: "AssigneeUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GroupChecklistItems_CreatedById",
                table: "GroupChecklistItems",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_GroupChecklistItems_GroupId_IsDone",
                table: "GroupChecklistItems",
                columns: new[] { "GroupId", "IsDone" });

            migrationBuilder.CreateIndex(
                name: "IX_GroupMessages_AuthorId",
                table: "GroupMessages",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_GroupMessages_GroupId_CreatedAt",
                table: "GroupMessages",
                columns: new[] { "GroupId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GroupMessages_GroupId_IsPinned",
                table: "GroupMessages",
                columns: new[] { "GroupId", "IsPinned" });

            migrationBuilder.CreateIndex(
                name: "IX_GroupPollOptions_PollId_Order",
                table: "GroupPollOptions",
                columns: new[] { "PollId", "Order" });

            migrationBuilder.CreateIndex(
                name: "IX_GroupPolls_CreatedById",
                table: "GroupPolls",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_GroupPolls_GroupId_CreatedAt",
                table: "GroupPolls",
                columns: new[] { "GroupId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GroupPollVotes_OptionId",
                table: "GroupPollVotes",
                column: "OptionId");

            migrationBuilder.CreateIndex(
                name: "IX_GroupPollVotes_UserId",
                table: "GroupPollVotes",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_TripGroups_Places_MeetupPlaceId",
                table: "TripGroups",
                column: "MeetupPlaceId",
                principalTable: "Places",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TripGroups_Places_MeetupPlaceId",
                table: "TripGroups");

            migrationBuilder.DropTable(
                name: "GroupChecklistItems");

            migrationBuilder.DropTable(
                name: "GroupMessages");

            migrationBuilder.DropTable(
                name: "GroupPollVotes");

            migrationBuilder.DropTable(
                name: "GroupPollOptions");

            migrationBuilder.DropTable(
                name: "GroupPolls");

            migrationBuilder.DropIndex(
                name: "IX_TripGroups_MeetupPlaceId",
                table: "TripGroups");

            migrationBuilder.DropColumn(
                name: "MeetupAt",
                table: "TripGroups");

            migrationBuilder.DropColumn(
                name: "MeetupNote",
                table: "TripGroups");

            migrationBuilder.DropColumn(
                name: "MeetupPlaceId",
                table: "TripGroups");

            migrationBuilder.DropColumn(
                name: "MeetupTitle",
                table: "TripGroups");
        }
    }
}

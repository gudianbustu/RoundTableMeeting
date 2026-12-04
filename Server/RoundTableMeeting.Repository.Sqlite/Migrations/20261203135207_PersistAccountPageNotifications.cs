using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoundTableMeeting.Repository.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class PersistAccountPageNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AccountEventTargets",
                columns: table => new
                {
                    Position = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ParticipantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MembershipRevision = table.Column<long>(type: "INTEGER", nullable: false),
                    MessageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Type = table.Column<string>(type: "TEXT", nullable: false),
                    ID = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountEventTargets", x => x.Position);
                    table.ForeignKey(
                        name: "FK_AccountEventTargets_MeetingMessages_MessageId_MeetingId",
                        columns: x => new { x.MessageId, x.MeetingId },
                        principalTable: "MeetingMessages",
                        principalColumns: new[] { "ID", "MeetingId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AccountPageSubscriptions",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SubscriptionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ConnectionId = table.Column<string>(type: "TEXT", nullable: false),
                    AppliedThrough = table.Column<long>(type: "INTEGER", nullable: false),
                    RecoveryThrough = table.Column<long>(type: "INTEGER", nullable: false),
                    OfferedPosition = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountPageSubscriptions", x => new { x.UserId, x.SubscriptionId });
                    table.ForeignKey(
                        name: "FK_AccountPageSubscriptions_UserAccounts_UserId",
                        column: x => x.UserId,
                        principalTable: "UserAccounts",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccountEventTargets_ID",
                table: "AccountEventTargets",
                column: "ID",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountEventTargets_MessageId_MeetingId",
                table: "AccountEventTargets",
                columns: new[] { "MessageId", "MeetingId" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountEventTargets_UserId_Position",
                table: "AccountEventTargets",
                columns: new[] { "UserId", "Position" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountEventTargets");

            migrationBuilder.DropTable(
                name: "AccountPageSubscriptions");
        }
    }
}

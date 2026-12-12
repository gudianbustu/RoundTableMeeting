using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoundTableMeeting.Repository.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class SceneLifecycleDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebEventSubscriptions");

            migrationBuilder.DropTable(
                name: "WebEventTargets");

            migrationBuilder.CreateTable(
                name: "SceneChanges",
                columns: table => new
                {
                    Position = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Room = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExtensionId = table.Column<string>(type: "TEXT", nullable: true),
                    Payload = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SceneChanges", x => x.Position);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SceneChanges_Room_Position",
                table: "SceneChanges",
                columns: new[] { "Room", "Position" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SceneChanges");

            migrationBuilder.CreateTable(
                name: "WebEventSubscriptions",
                columns: table => new
                {
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReceiverId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SubscriptionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AppliedThrough = table.Column<long>(type: "INTEGER", nullable: false),
                    ConnectionId = table.Column<string>(type: "TEXT", nullable: false),
                    MembershipRevision = table.Column<long>(type: "INTEGER", nullable: false),
                    OfferedPosition = table.Column<long>(type: "INTEGER", nullable: true),
                    StateSnapshotThrough = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebEventSubscriptions", x => new { x.MeetingId, x.ReceiverId, x.SubscriptionId });
                    table.ForeignKey(
                        name: "FK_WebEventSubscriptions_MeetingParticipants_ReceiverId",
                        column: x => x.ReceiverId,
                        principalTable: "MeetingParticipants",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WebEventTargets",
                columns: table => new
                {
                    Position = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MembershipRevision = table.Column<long>(type: "INTEGER", nullable: false),
                    ReceiverId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StatePayload = table.Column<string>(type: "TEXT", nullable: true),
                    SubjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Type = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebEventTargets", x => x.Position);
                    table.ForeignKey(
                        name: "FK_WebEventTargets_MeetingParticipants_ReceiverId",
                        column: x => x.ReceiverId,
                        principalTable: "MeetingParticipants",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebEventSubscriptions_ReceiverId",
                table: "WebEventSubscriptions",
                column: "ReceiverId");

            migrationBuilder.CreateIndex(
                name: "IX_WebEventTargets_ID",
                table: "WebEventTargets",
                column: "ID",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebEventTargets_MeetingId_ReceiverId_MembershipRevision_Position",
                table: "WebEventTargets",
                columns: new[] { "MeetingId", "ReceiverId", "MembershipRevision", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_WebEventTargets_ReceiverId",
                table: "WebEventTargets",
                column: "ReceiverId");
        }
    }
}

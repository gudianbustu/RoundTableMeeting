using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoundTableMeeting.Repository.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class PersistMeetingEventDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MeetingJoinFacts",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ParticipantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MembershipRevision = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingJoinFacts", x => x.ID);
                    table.ForeignKey(
                        name: "FK_MeetingJoinFacts_MeetingParticipants_ParticipantId",
                        column: x => x.ParticipantId,
                        principalTable: "MeetingParticipants",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MeetingJoinFacts_Meetings_MeetingId",
                        column: x => x.MeetingId,
                        principalTable: "Meetings",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SessionInboxEntries",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ParticipantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RemovalEpoch = table.Column<long>(type: "INTEGER", nullable: false),
                    MessageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Purpose = table.Column<string>(type: "TEXT", nullable: false),
                    Guide = table.Column<string>(type: "TEXT", nullable: false),
                    Completed = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionInboxEntries", x => x.ID);
                    table.ForeignKey(
                        name: "FK_SessionInboxEntries_MeetingMessages_MessageId_MeetingId",
                        columns: x => new { x.MessageId, x.MeetingId },
                        principalTable: "MeetingMessages",
                        principalColumns: new[] { "ID", "MeetingId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SessionInboxEntries_MeetingParticipants_ParticipantId_MeetingId",
                        columns: x => new { x.ParticipantId, x.MeetingId },
                        principalTable: "MeetingParticipants",
                        principalColumns: new[] { "ID", "MeetingId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WebEventSubscriptions",
                columns: table => new
                {
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReceiverId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SubscriptionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MembershipRevision = table.Column<long>(type: "INTEGER", nullable: false),
                    ConnectionId = table.Column<string>(type: "TEXT", nullable: false),
                    AppliedThrough = table.Column<long>(type: "INTEGER", nullable: false),
                    OfferedPosition = table.Column<long>(type: "INTEGER", nullable: true)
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
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReceiverId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MembershipRevision = table.Column<long>(type: "INTEGER", nullable: false),
                    Type = table.Column<string>(type: "TEXT", nullable: false),
                    SubjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ID = table.Column<Guid>(type: "TEXT", nullable: false)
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
                name: "IX_MeetingJoinFacts_MeetingId_ParticipantId_MembershipRevision",
                table: "MeetingJoinFacts",
                columns: new[] { "MeetingId", "ParticipantId", "MembershipRevision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeetingJoinFacts_ParticipantId",
                table: "MeetingJoinFacts",
                column: "ParticipantId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionInboxEntries_MeetingId_ParticipantId_RemovalEpoch_Completed",
                table: "SessionInboxEntries",
                columns: new[] { "MeetingId", "ParticipantId", "RemovalEpoch", "Completed" });

            migrationBuilder.CreateIndex(
                name: "IX_SessionInboxEntries_MessageId_MeetingId",
                table: "SessionInboxEntries",
                columns: new[] { "MessageId", "MeetingId" });

            migrationBuilder.CreateIndex(
                name: "IX_SessionInboxEntries_ParticipantId_MeetingId",
                table: "SessionInboxEntries",
                columns: new[] { "ParticipantId", "MeetingId" });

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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeetingJoinFacts");

            migrationBuilder.DropTable(
                name: "SessionInboxEntries");

            migrationBuilder.DropTable(
                name: "WebEventSubscriptions");

            migrationBuilder.DropTable(
                name: "WebEventTargets");
        }
    }
}

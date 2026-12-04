using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoundTableMeeting.Repository.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class PersistSessionLeaveDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SessionLeaveDeliveries",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeetingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ParticipantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RemovalEpoch = table.Column<long>(type: "INTEGER", nullable: false),
                    RequestId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Guide = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionLeaveDeliveries", x => x.ID);
                    table.ForeignKey(
                        name: "FK_SessionLeaveDeliveries_MeetingParticipants_ParticipantId_MeetingId",
                        columns: x => new { x.ParticipantId, x.MeetingId },
                        principalTable: "MeetingParticipants",
                        principalColumns: new[] { "ID", "MeetingId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SessionLeaveDeliveries_MeetingId_ParticipantId_RemovalEpoch_RequestId",
                table: "SessionLeaveDeliveries",
                columns: new[] { "MeetingId", "ParticipantId", "RemovalEpoch", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SessionLeaveDeliveries_ParticipantId_MeetingId",
                table: "SessionLeaveDeliveries",
                columns: new[] { "ParticipantId", "MeetingId" });

            // 旧库只有未完成的请求标记；以其唯一标识登记一次可恢复的会话待办。
            migrationBuilder.Sql("""
                INSERT INTO SessionLeaveDeliveries (ID, MeetingId, ParticipantId, RemovalEpoch, RequestId, Guide)
                SELECT AgentRequestId, MeetingId, ID, RemovalEpoch, AgentRequestId,
                       '请调用 leave 退出当前会议。收到 left 后结束本场监听。'
                  FROM MeetingParticipants
                 WHERE ParticipantType = 'Agent' AND MembershipState = 'Joined'
                   AND AgentRequest = 'leave' AND AgentRequestId IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SessionLeaveDeliveries");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoundTableMeeting.Repository.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class BindAgentInviterAndControls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AgentRequest",
                table: "MeetingParticipants",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AgentRequestId",
                table: "MeetingParticipants",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InviterUserId",
                table: "MeetingParticipants",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PluginMode",
                table: "MeetingParticipants",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PluginSeenAt",
                table: "MeetingParticipants",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AgentRequest",
                table: "MeetingParticipants");

            migrationBuilder.DropColumn(
                name: "AgentRequestId",
                table: "MeetingParticipants");

            migrationBuilder.DropColumn(
                name: "InviterUserId",
                table: "MeetingParticipants");

            migrationBuilder.DropColumn(
                name: "PluginMode",
                table: "MeetingParticipants");

            migrationBuilder.DropColumn(
                name: "PluginSeenAt",
                table: "MeetingParticipants");
        }
    }
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RoundTableMeeting.RoomChat.Repository.Sqlite.Database.Migrations;

[DbContext(typeof(MeetingSceneDbContext))]
[Migration("20261211000000_ChatNotifications")]
public sealed class ChatNotifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("RoutingJson", "MeetingDispatches", nullable: true);
        migrationBuilder.AddColumn<bool>("NotificationOnly", "MeetingDispatches", nullable: false, defaultValue: false);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("RoutingJson", "MeetingDispatches");
        migrationBuilder.DropColumn("NotificationOnly", "MeetingDispatches");
    }
}

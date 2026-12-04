using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoundTableMeeting.Repository.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class PersistOptionalWithdrawal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Withdrawn",
                table: "SessionInboxEntries",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // 旧库可能保存了已被点名模式撤销、但会话尚未来得及领取的可选接话。
            migrationBuilder.Sql("""
                UPDATE SessionInboxEntries AS e SET Completed = 1, Withdrawn = 1
                WHERE Purpose = 'OptionalResponse' AND EXISTS (
                    SELECT 1 FROM MeetingMessages m JOIN MeetingDiscussionChanges c
                    ON c.MeetingId = m.MeetingId AND c.FreeDiscussion = 0 AND c.Sequence > m.Sequence
                    WHERE m.MeetingId = e.MeetingId AND m.ID = e.MessageId
                )
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Withdrawn",
                table: "SessionInboxEntries");
        }
    }
}

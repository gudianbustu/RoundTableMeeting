using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoundTableMeeting.Repository.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class PurgeDeletedMeetingRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM AccountEventTargets
                WHERE NOT EXISTS (SELECT 1 FROM Meetings m WHERE m.ID = AccountEventTargets.MeetingId);
                DELETE FROM MeetingLifecycleProofs
                WHERE NOT EXISTS (SELECT 1 FROM Meetings m WHERE m.ID = MeetingLifecycleProofs.MeetingId);
                DELETE FROM MeetingDeletionOperations
                WHERE NOT EXISTS (SELECT 1 FROM Meetings m WHERE m.ID = MeetingDeletionOperations.MeetingId);
                DELETE FROM MeetingCreationReceipts WHERE State = 'Deleted' AND MeetingId IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

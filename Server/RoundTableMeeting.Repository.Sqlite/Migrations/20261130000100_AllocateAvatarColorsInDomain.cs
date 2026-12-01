using Microsoft.EntityFrameworkCore.Migrations;

namespace RoundTableMeeting.Repository.Sqlite.Migrations;

/// <summary>停止数据库端的头像槽位分配，保留已分配的槽位。</summary>
public partial class AllocateAvatarColorsInDomain : Migration
{
    /// <inheritdoc/>
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("""
            DROP TRIGGER MeetingParticipantColorInsert;
            DROP TRIGGER AvatarSelectionColorUpdate;
            DROP TRIGGER AvatarSelectionColorInsert;
            """);

    /// <inheritdoc/>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var action in new[] { "INSERT", "UPDATE OF Url" })
        {
            var trigger = action == "INSERT" ? "AvatarSelectionColorInsert" : "AvatarSelectionColorUpdate";
            migrationBuilder.Sql($"""
                CREATE TRIGGER {trigger} AFTER {action} ON AvatarSelections
                BEGIN
                    INSERT INTO AvatarColorAssignments (ParticipantId, MeetingId, Url, Slot)
                    SELECT p.ID, p.MeetingId, NEW.Url,
                           COALESCE((SELECT MAX(Slot) + 1 FROM AvatarColorAssignments
                                     WHERE MeetingId = p.MeetingId AND Url = NEW.Url), 0)
                    FROM MeetingParticipants p
                    WHERE COALESCE(p.UserId, p.ID) = NEW.OwnerId AND (p.UserId IS NOT NULL) = NEW.IsAccount
                    AND NOT EXISTS (SELECT 1 FROM AvatarColorAssignments
                                    WHERE ParticipantId = p.ID AND Url = NEW.Url);
                END;
                """);
        }

        migrationBuilder.Sql("""
            CREATE TRIGGER MeetingParticipantColorInsert AFTER INSERT ON MeetingParticipants
            BEGIN
                INSERT INTO AvatarColorAssignments (ParticipantId, MeetingId, Url, Slot)
                SELECT NEW.ID, NEW.MeetingId, a.Url,
                       COALESCE((SELECT MAX(Slot) + 1 FROM AvatarColorAssignments
                                 WHERE MeetingId = NEW.MeetingId AND Url = a.Url), 0)
                FROM AvatarSelections a
                WHERE a.OwnerId = COALESCE(NEW.UserId, NEW.ID) AND a.IsAccount = (NEW.UserId IS NOT NULL);
            END;
            """);
    }
}

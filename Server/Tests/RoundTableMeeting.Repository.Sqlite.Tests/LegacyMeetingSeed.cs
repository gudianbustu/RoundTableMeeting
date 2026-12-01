using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Tests;

internal static class LegacyMeetingSeed
{
    public static Task InsertAsync(RoundTableMeetingDbContext db, Meeting meeting)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Meetings (ID, Name, Description, CreatorUserId, MeetingCode, LifecycleState, CreatedAtUtc)
            VALUES ({meeting.ID}, {meeting.Name}, {meeting.Description}, {meeting.CreatorUserId}, {meeting.MeetingCode},
                    {meeting.LifecycleState.ToString()}, {meeting.CreatedAtUtc})
            """, TestContext.Current.CancellationToken);
}

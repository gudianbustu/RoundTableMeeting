using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Repository.Sqlite.Database;
namespace RoundTableMeeting.Repository.Sqlite.Tests;

internal static class LegacyMessageSeed
{
    public static Task InsertAsync(RoundTableMeetingDbContext db, MeetingMessage message)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO MeetingMessages (ID, MeetingId, Sequence, AuthorParticipantId, AuthorKind, AuthorDisplayName, Content, ClientSubmissionId, CreatedAtUtc)
            VALUES ({message.ID}, {message.MeetingId}, {message.Sequence}, {message.AuthorParticipantId}, {message.AuthorKind.ToString()},
                    {message.AuthorDisplayName}, {message.Content}, {message.ClientSubmissionId}, {message.CreatedAtUtc})
            """);

    public static Task InsertMentionAsync(RoundTableMeetingDbContext db, MessageMention mention)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO MessageMentions (ID, MeetingId, MessageId, TargetParticipantId, TargetDisplayName, StartOffset, Length)
            VALUES ({mention.ID}, {mention.MeetingId}, {mention.MessageId}, {mention.TargetParticipantId},
                    {mention.TargetDisplayName}, {mention.StartOffset}, {mention.Length})
            """, TestContext.Current.CancellationToken);
}

using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Domain.Repositories;

public sealed record VisibleMessage(MeetingMessage Message, long Sequence, string? CurrentAuthorName = null);

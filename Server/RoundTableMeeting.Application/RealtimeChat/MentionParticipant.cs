using System.Globalization;
using System.Text;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Application.RealtimeChat;

public sealed record MentionParticipant(Guid Id, string DisplayName, string NormalizedDisplayName);

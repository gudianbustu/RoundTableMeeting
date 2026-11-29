using System.Globalization;
using System.Text;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Application.RealtimeChat;

public sealed record ParsedMention(Guid ParticipantId, string DisplayName, int StartOffset, int Length, bool IsGroup = false);

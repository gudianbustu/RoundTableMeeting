using System.Globalization;
using System.Text;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Application.RealtimeChat;

public interface IMessageMentionParser
{
    IReadOnlyList<ParsedMention> Parse(string content, IReadOnlyList<MentionParticipant> participants, IReadOnlyList<RoundTableMeeting.Abstraction.Contracts.RealtimeChat.MentionCandidateDto>? candidates = null);
}

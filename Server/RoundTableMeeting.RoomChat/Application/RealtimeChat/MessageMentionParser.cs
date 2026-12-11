using System.Globalization;
using System.Text;
using RoundTableMeeting.RoomChat.Domain.Entities;
namespace RoundTableMeeting.RoomChat.Application.RealtimeChat;

/// <inheritdoc/>
public sealed class MessageMentionParser : IMessageMentionParser
{
    /// <inheritdoc/>
    public IReadOnlyList<ParsedMention> Parse(string content, IReadOnlyList<MentionParticipant> participants, IReadOnlyList<RoundTableMeeting.RoomChat.Abstraction.Contracts.RealtimeChat.MentionCandidateDto>? candidates = null)
    {
        if (candidates is null || candidates.Count == 0) return [];
        var byId = participants.ToDictionary(participant => participant.Id);
        var validated = new List<ParsedMention>();
        foreach (var candidate in candidates.OrderBy(candidate => candidate.StartOffset))
        {
            if (!byId.TryGetValue(candidate.ParticipantId, out var participant)
                || candidate.StartOffset < 0
                || candidate.Length <= 1
                || candidate.StartOffset > content.Length - candidate.Length
                || validated.Any(item => item.StartOffset < candidate.StartOffset + candidate.Length && candidate.StartOffset < item.StartOffset + item.Length)) continue;
            var expected = "@" + participant.DisplayName;
            if (!string.Equals(content.Substring(candidate.StartOffset, candidate.Length).Normalize(NormalizationForm.FormC), expected, StringComparison.Ordinal)) continue;
            validated.Add(new(participant.Id, participant.DisplayName, candidate.StartOffset, candidate.Length));
        }
        return validated;
    }
}

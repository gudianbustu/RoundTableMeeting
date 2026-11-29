using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public interface IResolvedMessageAppendCore
{
    Task<ResolvedMessageAppendResult> AppendScopedAsync(Guid meetingId, ResolvedMessageAuthor author, SubmitMessageRequest request, CancellationToken ct = default)
    {
        if (request.Visibility is not (null or "public") || request.RecipientParticipantId.HasValue
            || request.ReplyToMessageId.HasValue || request.AttachmentIds?.Count > 0)
            throw new NotSupportedException("This implementation does not support scoped messages.");
        return AppendAsync(meetingId, author, request.Content, request.ClientSubmissionId, request.MentionCandidates, ct);
    }
    Task<ResolvedMessageAppendResult> AppendAsync(
        Guid meetingId, ResolvedMessageAuthor author, string content, Guid clientSubmissionId,
        IReadOnlyList<MentionCandidateDto>? mentionCandidates = null, CancellationToken cancellationToken = default);

    Task<ResolvedMessageAppendResult> AppendAgentAsync(
        Guid meetingId,
        Guid participantId,
        string authorDisplayName,
        string content,
        Guid clientSubmissionId,
        CancellationToken cancellationToken = default);
}

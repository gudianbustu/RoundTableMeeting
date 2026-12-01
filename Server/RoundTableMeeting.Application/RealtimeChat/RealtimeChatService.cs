using System.Security.Cryptography;
using System.Text;
using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.UnitOfWork;
using DomainAuthorKind = RoundTableMeeting.Domain.Enums.MessageAuthorKind;
using TransportAuthorKind = RoundTableMeeting.Abstraction.Contracts.RealtimeChat.MessageAuthorKind;
namespace RoundTableMeeting.Application.RealtimeChat;
/// <summary>处理会议消息发送、历史读取和订阅授权。</summary>
/// <param name="currentUser">当前用户上下文。</param>
/// <param name="meetings">会议仓储。</param>
/// <param name="participants">会议中的参会身份及成员状态仓储。</param>
/// <param name="messages">消息仓储。</param>
/// <param name="runner">会议事务执行器。</param>
/// <param name="appendCore">已解析的消息追加消息核心实现。</param>
/// <param name="options">实时聊天配置项。</param>
/// <param name="realtimeGate">会议实时并发访问控制。</param>
/// <param name="lifecycleService">会议生命周期服务。</param>
/// <param name="visibility">消息可见范围仓储。</param>
/// <param name="mapper">映射器。</param>
/// <param name="agentContext">Agent上下文。</param>
public sealed class RealtimeChatService(ICurrentUserContext currentUser, IMeetingRepository meetings, IMeetingParticipantRepository participants, IMessageRepository messages, IMeetingTransactionService runner, IResolvedMessageAppendCore appendCore, RealtimeChatOptions options, IMeetingRealtimeGate realtimeGate, IMeetingLifecycleService lifecycleService, IMessageVisibilityRepository visibility, VisibleMessageMapper mapper, MeetingAgentContext? agentContext = null) : IMessageLookupService, IScopedDependency<IMessageLookupService>, IMessageAppendService, IMessageHistoryService, IMeetingChatSubscriptionService, IScopedDependency<IMessageAppendService>, IScopedDependency<IMessageHistoryService>, IScopedDependency<IMeetingChatSubscriptionService>
{
    /// <inheritdoc/>
    public Task<MessageOperationResult<MessageDto>> AppendHumanAsync(Guid meetingId, SubmitMessageRequest request, CancellationToken ct = default) => AppendAsync(meetingId, request, DomainAuthorKind.Human, ct);
    /// <inheritdoc/>
    public async Task<MessageOperationResult<MessageDto>> AppendSystemAsync(Guid meetingId, SystemMessageSubmission submission, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(submission.Code) || string.IsNullOrWhiteSpace(submission.OccurrenceKey)) return Invalid<MessageDto>("submission");
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(submission.Code + "\0" + submission.OccurrenceKey)); var id = new Guid(bytes[..16]);
        return await AppendAsync(meetingId, new SubmitMessageRequest(id, submission.Content, Visibility: "public"), DomainAuthorKind.System, ct, submission.AuthorDisplayName);
    }
    private async Task<MessageOperationResult<MessageDto>> AppendAsync(Guid meetingId, SubmitMessageRequest request, DomainAuthorKind kind, CancellationToken ct, string? systemName = null)
    {
        if (kind != DomainAuthorKind.System && agentContext?.ParticipantFor(meetingId) is null && (currentUser.UserId is not Guid userId || userId == Guid.Empty)) return new(MessageOperationStatus.Unauthenticated);
        using var sharedLease = await (agentContext?.AcquireSharedAsync(realtimeGate, meetingId, ct) ?? realtimeGate.AcquireSharedAsync(meetingId, ct));
        if (sharedLease is null) return new(await UnavailableStatus(meetingId, currentUser.UserId.GetValueOrDefault(), ct));
        var effectiveUserId = currentUser.UserId.GetValueOrDefault();
        if (request.ClientSubmissionId == Guid.Empty) return Invalid<MessageDto>("clientSubmissionId");
        var meeting = await meetings.FindActiveByIdAsync(meetingId, ct); if (meeting is null) return new(await UnavailableStatus(meetingId, effectiveUserId, ct));
        var participant = kind == DomainAuthorKind.System ? null : await ResolveParticipant(meetingId, effectiveUserId, ct); if (kind != DomainAuthorKind.System && participant is null) return new(MessageOperationStatus.MeetingNotFound);
        if (participant?.MembershipState == Domain.Enums.MeetingMembershipState.Left) return new(MessageOperationStatus.MembershipLeft);
        try
        {
            var result = await runner.RunAsync(token => appendCore.AppendScopedAsync(meetingId,
                kind == DomainAuthorKind.System ? new(null, systemName ?? "System", TransportAuthorKind.System)
                    : new(participant!.ID, participant.DisplayName, participant.ParticipantType == ParticipantType.Agent ? TransportAuthorKind.Agent : TransportAuthorKind.Human), request, token), ct);
            var persisted = await messages.FindByIdAsync(meetingId, result.MessageId, ct)
                ?? throw new InvalidOperationException("The committed message could not be read.");
            // System append is internal and has no viewer; its position must never be presented as a user's cursor.
            var row = participant is null ? new VisibleMessage(persisted, 0)
                : await visibility.FindAsync(meetingId, participant.ID, result.MessageId, ct: ct)
                    ?? throw new InvalidOperationException("The committed projection could not be read.");
            return new(result.Replayed ? MessageOperationStatus.Replayed : MessageOperationStatus.Created, await mapper.MapAsync(row, ct));
        }
        catch (RoundTableMeeting.Domain.Exceptions.MeetingMessageAccessException exception)
        {
            return exception.Code switch
            {
                "reply_reference_required" => new(MessageOperationStatus.ReplyReferenceRequired),
                "discussion_ended" => new(MessageOperationStatus.DiscussionEnded),
                "membership_left" => new(MessageOperationStatus.MembershipLeft),
                "submission_mismatch" => new(MessageOperationStatus.SubmissionMismatch),
                "meeting_not_found" => new(MessageOperationStatus.MeetingNotFound),
                "message_not_found" => new(MessageOperationStatus.MessageNotFound),
                "recipient_unavailable" => new(MessageOperationStatus.RecipientUnavailable),
                "reply_scope_mismatch" => new(MessageOperationStatus.ReplyScopeMismatch),
                "attachment_unavailable" => new(MessageOperationStatus.AttachmentUnavailable),
                _ => new(MessageOperationStatus.ValidationFailed, Errors: new Dictionary<string, string[]> { [exception.Code] = [exception.Code] })
            };
        }
        catch (ArgumentException) { return Invalid<MessageDto>("message"); }
        catch (RoundTableMeeting.Domain.Exceptions.MessageAppendConflictException)
        {
            // A concurrent winner is checked by the same complete-payload replay validation on retry.
            return new(MessageOperationStatus.Conflict);
        }
    }

    /// <inheritdoc/>
    public async Task<MessageOperationResult<MessagePageDto>> GetPageAsync(Guid meetingId, MessagePageRequest request, CancellationToken ct = default)
    {
        var userId = currentUser.UserId.GetValueOrDefault(); if (userId == Guid.Empty && agentContext?.ParticipantFor(meetingId) is null) return new(MessageOperationStatus.Unauthenticated);
        if (request.BeforeSequence.HasValue && request.AfterSequence.HasValue || request.BeforeSequence.HasValue && request.ThroughSequence.HasValue || request.BeforeSequence < 0 || request.AfterSequence < 0 || request.ThroughSequence < 0 || request.ThroughSequence < request.AfterSequence) return Invalid<MessagePageDto>("cursor");
        using var sharedLease = await (agentContext?.AcquireSharedAsync(realtimeGate, meetingId, ct) ?? realtimeGate.AcquireSharedAsync(meetingId, ct));
        if (sharedLease is null) return new(await UnavailableStatus(meetingId, currentUser.UserId.GetValueOrDefault(), ct));
        var meeting = await meetings.FindActiveByIdAsync(meetingId, ct);
        var participant = meeting is null ? null : await ResolveParticipant(meetingId, userId, ct);
        if (meeting is null) return new(await UnavailableStatus(meetingId, userId, ct));
        if (participant is null) return new(MessageOperationStatus.MeetingNotFound);
        var through = request.ThroughSequence;
        if (participant.MembershipState == Domain.Enums.MeetingMembershipState.Left)
            through = Math.Min(through ?? long.MaxValue, participant.LeftThroughSequence!.Value);
        var limit = request.Limit ?? options.HistoryPageSize; if (limit is < 1 || limit > options.MaxHistoryPageSize) return Invalid<MessagePageDto>("limit");
        if (request.Scope is not ("all" or "public" or "private") || request.Scope == "public" && request.PeerParticipantId.HasValue
            || request.PeerParticipantId == Guid.Empty || request.PeerParticipantId == participant.ID) return Invalid<MessagePageDto>("scope");
        if (request.PeerParticipantId is Guid peer && !(await participants.ListAsync(meetingId, ct)).Any(p => p.ID == peer))
            return Invalid<MessagePageDto>("peerParticipantId");
        var watermark = await visibility.HighWatermarkAsync(meetingId, participant.ID, ct);
        through = Math.Min(through ?? watermark, watermark);
        var rows = await visibility.PageAsync(meetingId, participant.ID, request.Scope, request.PeerParticipantId,
            request.BeforeSequence, request.AfterSequence, through, limit + 1, ct);
        var more = rows.Count > limit;
        var selected = request.AfterSequence.HasValue ? rows.Take(limit) : rows.TakeLast(limit);
        var dtos = new List<MessageDto>();
        foreach (var row in selected) dtos.Add(await mapper.MapAsync(row, ct));
        var first = dtos.FirstOrDefault()?.Sequence; var last = dtos.LastOrDefault()?.Sequence;
        return new(MessageOperationStatus.Success, new(dtos, !request.AfterSequence.HasValue && more,
            request.AfterSequence.HasValue && more, first, last, first, last) { VisibleThroughSequence = through.Value });
    }
    /// <inheritdoc/>
    public async Task<MessageOperationResult<UnreadActivityDto>> GetUnreadActivityAsync(Guid meetingId, long? afterSequence, CancellationToken ct = default)
    {
        if (afterSequence < 0) return Invalid<UnreadActivityDto>("afterSequence");
        var userId = currentUser.UserId.GetValueOrDefault();
        using var lease = await realtimeGate.AcquireSharedAsync(meetingId, ct);
        if (lease is null) return new(await UnavailableStatus(meetingId, userId, ct));
        var access = await AuthorizeAsync(meetingId, userId, ct);
        if (access.Data is not { } member) return new(access.Status);
        var through = member.HighWatermarkSequence;
        if (afterSequence is not long after || after >= through)
            return new(MessageOperationStatus.Success, new(member.ParticipantId, through, []));
        var counts = await visibility.CountIncomingAsync(meetingId, member.ParticipantId, after, through, ct);
        var scopes = counts.Select(c => new UnreadActivityScopeDto(c.PeerParticipantId.HasValue ? "private" : "public",
            c.PeerParticipantId, c.Count, c.LastSequence)).ToArray();
        return new(MessageOperationStatus.Success, new(member.ParticipantId, through, scopes));
    }

    /// <inheritdoc/>
    public async Task<MessageOperationResult<MeetingChatSubscriptionAccessDto>> AuthorizeAsync(Guid meetingId, Guid userId, CancellationToken ct = default)
    {
        if (userId == Guid.Empty) return new(MessageOperationStatus.Unauthenticated);
        var meeting = await meetings.FindActiveByIdAsync(meetingId, ct);
        var p = meeting is null ? null : await ResolveParticipant(meetingId, userId, ct);
        if (meeting is null || p is null) return new(MessageOperationStatus.MeetingNotFound);
        if (p.MembershipState == MeetingMembershipState.Left) return new(MessageOperationStatus.MembershipLeft);
        return new(MessageOperationStatus.Success, new(p.ID, await visibility.HighWatermarkAsync(meetingId, p.ID, ct)));
    }
    /// <inheritdoc/>
    public async Task<MessageOperationResult<MessageDto>> GetMessageAsync(Guid meetingId, Guid messageId, CancellationToken ct = default)
    {
        var userId = currentUser.UserId.GetValueOrDefault(); if (userId == Guid.Empty && agentContext?.ParticipantFor(meetingId) is null) return new(MessageOperationStatus.Unauthenticated);
        using var lease = await (agentContext?.AcquireSharedAsync(realtimeGate, meetingId, ct) ?? realtimeGate.AcquireSharedAsync(meetingId, ct));
        if (lease is null || await meetings.FindActiveByIdAsync(meetingId, ct) is null) return new(await UnavailableStatus(meetingId, userId, ct));
        var p = await ResolveParticipant(meetingId, userId, ct);
        if (p is null) return new(MessageOperationStatus.MeetingNotFound);
        var row = await visibility.FindAsync(meetingId, p.ID, messageId, p.LeftThroughSequence, ct);
        return row is null ? new(MessageOperationStatus.MessageNotFound) : new(MessageOperationStatus.Success, await mapper.MapAsync(row, ct));
    }
    /// <inheritdoc/>
    public async Task<MessageOperationResult<SubmissionStatusDto>> GetSubmissionAsync(Guid meetingId, Guid submissionId, CancellationToken ct = default)
    {
        var userId = currentUser.UserId.GetValueOrDefault(); if (userId == Guid.Empty && agentContext?.ParticipantFor(meetingId) is null) return new(MessageOperationStatus.Unauthenticated);
        using var lease = await (agentContext?.AcquireSharedAsync(realtimeGate, meetingId, ct) ?? realtimeGate.AcquireSharedAsync(meetingId, ct));
        if (lease is null || await meetings.FindActiveByIdAsync(meetingId, ct) is null) return new(await UnavailableStatus(meetingId, userId, ct));
        var p = await ResolveParticipant(meetingId, userId, ct);
        if (p is null) return new(MessageOperationStatus.MeetingNotFound);
        var message = await messages.FindBySubmissionAsync(meetingId, p.ID, submissionId, ct);
        var row = message is null ? null : await visibility.FindAsync(meetingId, p.ID, message.ID, p.LeftThroughSequence, ct);
        return new(MessageOperationStatus.Success, row is null ? new("not_found", null) : new("saved", await mapper.MapAsync(row, ct)));
    }
    private async Task<MeetingParticipant?> ResolveParticipant(Guid meetingId, Guid userId, CancellationToken ct)
        => agentContext?.ParticipantFor(meetingId) is Guid agentId
            ? (await participants.ListAsync(meetingId, ct)).SingleOrDefault(p => p.ID == agentId && p.ParticipantType == ParticipantType.Agent)
            : await participants.FindByUserAsync(meetingId, userId, ct);
    private async Task<MessageOperationStatus> UnavailableStatus(Guid meetingId, Guid userId, CancellationToken cancellationToken)
        => await lifecycleService.GetMemberStateAsync(meetingId, userId, cancellationToken) switch
        {
            "deleting" => MessageOperationStatus.MeetingDeleting,
            "deleted" => MessageOperationStatus.MeetingDeleted,
            _ => MessageOperationStatus.MeetingNotFound
        };
    private static MessageOperationResult<T> Invalid<T>(string field) => new(MessageOperationStatus.ValidationFailed, Errors: new Dictionary<string,string[]> { [field] = ["The value is invalid."] });
}

using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Application.EventBus;
using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.Meetings;
using RoundTableMeeting.Abstraction.Enums;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.UnitOfWork;
namespace RoundTableMeeting.Application.Meetings;

/// <inheritdoc/>
public sealed class MeetingMembershipService(IMeetingRepository meetings, IMeetingParticipantRepository participants,
    IMessageVisibilityRepository visibility, IMeetingLifecycleRepository lifecycle, IMeetingTransactionService runner,
    IUnitOfWork unitOfWork, IMeetingRealtimeGate gate, IMeetingRealtimeTermination termination, RealtimeChatOptions options, IEventBus bus)
    : IMeetingMembershipService, IScopedDependency<IMeetingMembershipService>
{
    /// <inheritdoc/>
    public Task<MeetingOperationResult<MeetingMembershipDto>> LeaveAsync(Guid meetingId, Guid participantId, Guid operationId, CancellationToken cancellationToken = default)
        => EndMembershipAsync(meetingId, participantId, operationId, null, cancellationToken);

    /// <inheritdoc/>
    public Task<MeetingOperationResult<MeetingMembershipDto>> RemoveAsync(Guid meetingId, Guid requesterUserId, Guid participantId, Guid operationId, CancellationToken ct)
        => EndMembershipAsync(meetingId, participantId, operationId, requesterUserId, ct);

    private async Task<MeetingOperationResult<MeetingMembershipDto>> EndMembershipAsync(Guid meetingId, Guid participantId, Guid operationId, Guid? requesterUserId, CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty) return new(MeetingOperationStatus.ValidationFailed,
            Errors: new Dictionary<string, string[]> { ["operationId"] = ["A non-empty operation ID is required."] });
        using var lease = await gate.AcquireExclusiveMutationAsync(meetingId, TimeSpan.FromSeconds(options.GateCloseTimeoutSeconds), cancellationToken);
        if (lease is null) return new(MeetingOperationStatus.DeleteBusy);
        var result = await runner.RunAsync(async token =>
        {
            var meeting = await meetings.FindActiveByIdAsync(meetingId, token);
            var roster = await participants.ListAsync(meetingId, token);
            var participant = roster.SingleOrDefault(p => p.ID == participantId);
            if (meeting is null || participant is null) return (new MeetingOperationResult<MeetingMembershipDto>(MeetingOperationStatus.MeetingNotFound), false);
            if (requesterUserId.HasValue && meeting.CreatorUserId != requesterUserId.Value)
            {
                var requester = await participants.FindByUserAsync(meetingId, requesterUserId.Value, token);
                return (new MeetingOperationResult<MeetingMembershipDto>(requester?.MembershipState == MeetingMembershipState.Joined
                    ? MeetingOperationStatus.CreatorRequired : MeetingOperationStatus.MeetingNotFound), false);
            }
            if (participant.UserId == meeting.CreatorUserId) return (new MeetingOperationResult<MeetingMembershipDto>(MeetingOperationStatus.CreatorCannotLeave), false);
            var previous = await lifecycle.FindLeaveAsync(meetingId, participantId, operationId, token);
            if (previous is not null) return (new MeetingOperationResult<MeetingMembershipDto>(MeetingOperationStatus.Success,
                new(participantId, "left", previous.VisibleThroughSequence, previous.MembershipRevision)),
                participant.MembershipState == MeetingMembershipState.Left && participant.MembershipRevision == previous.MembershipRevision);
            if (participant.MembershipState == MeetingMembershipState.Left)
            {
                unitOfWork.RegisterAdd(MeetingLeaveOperation.Create(participant, operationId));
                return (new MeetingOperationResult<MeetingMembershipDto>(MeetingOperationStatus.Success,
                    new(participantId, "left", participant.LeftThroughSequence, participant.MembershipRevision)), false);
            }
            var sequence = await visibility.HighWatermarkAsync(meetingId, participantId, token);
            if (requesterUserId.HasValue) participant.Remove(sequence);
            else participant.Leave(sequence);
            unitOfWork.RegisterEdit(participant);
            unitOfWork.RegisterAdd(MeetingLeaveOperation.Create(participant, operationId));
            bus.Publish(new MembershipEnded(participant, roster, requesterUserId.HasValue));
            return (new MeetingOperationResult<MeetingMembershipDto>(MeetingOperationStatus.Success,
                new(participantId, "left", participant.LeftThroughSequence, participant.MembershipRevision)), true);
        }, cancellationToken);
        if (result.Item2 && result.Item1.Data is { } receipt)
        {
            var factId = requesterUserId.HasValue ? ParticipantRemoved.FactIdFor(meetingId, participantId, receipt.MembershipRevision)
                : ParticipantLeft.FactIdFor(meetingId, participantId, receipt.MembershipRevision);
            await termination.TerminateParticipantAsync(meetingId, participantId, factId, CancellationToken.None);
        }
        return result.Item1;
    }
}

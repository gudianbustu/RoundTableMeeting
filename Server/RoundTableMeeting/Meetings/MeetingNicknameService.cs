using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Application.EventBus;
using RoundTableMeeting.Abstraction.Enums;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Exceptions;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Domain.UnitOfWork;
using RoundTableMeeting.Scenes;

namespace RoundTableMeeting.Meetings;

/// <summary>会议昵称服务。</summary>
/// <param name="meetings">会议仓储。</param>
/// <param name="members">会议中的参会身份及成员状态仓储。</param>
/// <param name="transactions">会议事务执行器。</param>
/// <param name="unitOfWork">登记实体变更并提交的工作单元。</param>
/// <param name="bus">在改名事务内登记网页投递。</param>
/// <param name="notifications">通知当前房间的场景刷新成员名单。</param>
public sealed class MeetingNicknameService(IMeetingRepository meetings, IMeetingParticipantRepository members,
    IMeetingTransactionService transactions, IUnitOfWork unitOfWork, IEventBus bus, SceneRosterNotifications notifications)
{
    /// <summary>修改真人参会者在会议中的显示名。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="userId">用户标识。</param>
    /// <param name="name">目标名称。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>会议操作状态。</returns>
    public Task<MeetingOperationStatus> RenameHumanAsync(Guid meetingId, Guid userId, string name, CancellationToken ct)
        => RenameAsync(meetingId, member => member.UserId == userId && member.ParticipantType == ParticipantType.Human, name, ct);

    /// <summary>修改 Agent 在会议中的显示名。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="name">目标名称。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>会议操作状态。</returns>
    public Task<MeetingOperationStatus> RenameAgentAsync(Guid meetingId, Guid participantId, string name, CancellationToken ct)
        => RenameAsync(meetingId, member => member.ID == participantId && member.ParticipantType == ParticipantType.Agent, name, ct);

    private async Task<MeetingOperationStatus> RenameAsync(Guid meetingId, Func<MeetingParticipant, bool> isSelf, string name, CancellationToken ct)
    {
        try
        {
            var renamed = false;
            var result = await transactions.RunAsync(async token =>
            {
                if (await meetings.FindActiveByIdAsync(meetingId, token) is null) return MeetingOperationStatus.MeetingNotFound;
                var roster = await members.ListAsync(meetingId, token);
                var self = roster.SingleOrDefault(isSelf);
                if (self?.MembershipState != MeetingMembershipState.Joined) return MeetingOperationStatus.MeetingNotFound;
                var oldName = self.DisplayName;
                self.Rename(name);
                if (oldName == self.DisplayName) return MeetingOperationStatus.Success;
                if (roster.Any(other => other.ID != self.ID && other.NormalizedDisplayName == self.NormalizedDisplayName))
                    return MeetingOperationStatus.DisplayNameTaken;
                unitOfWork.RegisterEdit(self);
                bus.Publish(new ParticipantRenamed(self, roster));
                renamed = true;
                return MeetingOperationStatus.Success;
            }, ct);
            if (renamed && result == MeetingOperationStatus.Success) await notifications.PublishAsync(meetingId);
            return result;
        }
        catch (ArgumentException) { return MeetingOperationStatus.ValidationFailed; }
        catch (MeetingJoinConflictException) { return MeetingOperationStatus.DisplayNameTaken; }
    }
}

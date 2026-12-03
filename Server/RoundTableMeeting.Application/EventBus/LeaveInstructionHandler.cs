using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>为目标会话生成可重领的退会指引。</summary>
public sealed class LeaveInstructionHandler : IEventHandler<LeaveRequested, LeaveInstruction>, IScopedDependency<IEventHandler<LeaveRequested, LeaveInstruction>>
{
    /// <inheritdoc/>
    public LeaveInstruction Handle(LeaveRequested fact, Guid participantId)
    {
        if (fact.TargetParticipantId != participantId || participantId == Guid.Empty)
            throw new InvalidOperationException("无权领取该退会请求。");
        const string type = "SessionPromptDelivery";
        return new(MeetingDeliveryId.Create(fact.MeetingId, fact.RequestId, participantId, type),
            type, "ActionRequired", "请调用 leave 退出当前会议。收到 left 后结束本场监听。");
    }
}

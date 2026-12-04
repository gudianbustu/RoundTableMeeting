using System.Text.Json;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>按业务事实的成员代次保存每个网页身份有权接收的状态。</summary>
/// <typeparam name="TFact">具备成员名单的在线或活动事实。</typeparam>
/// <param name="unitOfWork">状态发布的工作单元。</param>
public abstract class MemberStatePublisher<TFact>(IUnitOfWork unitOfWork) : IEventPublisher<TFact> where TFact : MemberStateChanged
{
    /// <inheritdoc/>
    public abstract void Publish(TFact fact);

    /// <summary>在业务事务中为具有可见投影的网页身份登记事件。</summary>
    /// <param name="fact">来源事实。</param>
    /// <param name="type">端侧指令。</param>
    /// <param name="project">根据接收身份选择可见载荷；无权接收时返回空。</param>
    protected void Register(TFact fact, string type, Func<Guid, object?> project)
    {
        var source = Guid.NewGuid();
        foreach (var member in fact.Roster)
        {
            if (member.MeetingId != fact.MeetingId || member.MembershipState != MeetingMembershipState.Joined || member.ParticipantType != ParticipantType.Human) continue;
            if (project(member.ID) is not { } projection) continue;
            var id = MeetingDeliveryId.Create(fact.MeetingId, source, member.ID, type);
            unitOfWork.RegisterAdd(WebEventTarget.Create(fact.MeetingId, source, member.ID, member.MembershipRevision, type, fact.Subject, id,
                JsonSerializer.Serialize(projection, JsonSerializerOptions.Web)));
        }
    }
}

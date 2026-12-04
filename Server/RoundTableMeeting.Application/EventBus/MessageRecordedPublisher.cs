using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.UnitOfWork;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>在发言事务中为获准的网页和会话创建持久化投递。</summary>
/// <param name="unitOfWork">负责一起提交消息及出站事件的工作单元。</param>
public sealed class MessageRecordedPublisher(IUnitOfWork unitOfWork)
    : IEventPublisher<MessageRecorded>, IScopedDependency<IEventPublisher<MessageRecorded>>
{
    /// <inheritdoc/>
    public void Publish(MessageRecorded fact)
    {
        var message = fact.Message;
        var targets = fact.Mentions.Select(mention => mention.ParticipantId).ToHashSet();
        var isPrivate = message.Visibility == "private";
        var optional = fact.Turn?.Optional == true;
        var (purpose, guide) = MessageProjection.SessionInstruction(optional);
        foreach (var member in fact.Roster)
        {
            if (member.MembershipState != MeetingMembershipState.Joined) continue;
            var isSender = member.ID == message.AuthorParticipantId;
            var isRecipient = member.ID == message.RecipientParticipantId;
            if (isPrivate && !isSender && !isRecipient) continue;
            if (member.ParticipantType == ParticipantType.Human)
            {
                var type = isPrivate ? "AppendPrivateMessage" : "AppendPublicMessage";
                var eventId = MeetingDeliveryId.Create(message.MeetingId, message.ID, member.ID, type);
                unitOfWork.RegisterAdd(WebEventTarget.Create(message.MeetingId, message.ID, member.ID,
                    member.MembershipRevision, type, message.ID, eventId));
                if (!isSender && member.UserId is Guid account)
                {
                    RegisterAccountNotice(message, member, account, "RefreshAccountUnread");
                    if (targets.Contains(member.ID))
                        RegisterAccountNotice(message, member, account, "ShowHumanMention");
                }
                continue;
            }
            if (isSender || message.AuthorKind == MessageAuthorKind.System) continue;
            if (!(isRecipient || targets.Contains(member.ID) || (optional && targets.Count == 0))) continue;
            var sessionEventId = MeetingDeliveryId.Create(message.MeetingId, message.ID, member.ID, "SessionPromptDelivery");
            unitOfWork.RegisterAdd(new SessionInboxEntry(sessionEventId, message, member, purpose, guide));
        }
    }

    private void RegisterAccountNotice(MeetingMessage message, MeetingParticipant member, Guid account, string type)
        => unitOfWork.RegisterAdd(new AccountEventTarget(MeetingDeliveryId.Create(message.MeetingId, message.ID, account, type))
        {
            UserId = account, MeetingId = message.MeetingId, MessageId = message.ID,
            ParticipantId = member.ID, MembershipRevision = member.MembershipRevision, Type = type
        });
}

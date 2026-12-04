namespace RoundTableMeeting.Domain.Entities;

/// <summary>发言事务为人类账号生成的通知，只保存授权引用。</summary>
public sealed class AccountEventTarget : BaseEntity
{
    private AccountEventTarget() { }

    /// <summary>收件顺序，仅供服务端使用。</summary>
    public long Position { get; init; }
    /// <summary>所有目标页面共用的稳定标识。</summary>
    /// <param name="id">根据来源消息和接收账号派生的唯一标识。</param>
    public AccountEventTarget(Guid id) { ID = id; }
    /// <summary>拥有网页订阅的账号。</summary>
    public Guid UserId { get; init; }
    /// <summary>来源会议。</summary>
    public Guid MeetingId { get; init; }
    /// <summary>接收人的在会身份。</summary>
    public Guid ParticipantId { get; init; }
    /// <summary>产生授权时的成员代次。</summary>
    public long MembershipRevision { get; init; }
    /// <summary>发言标识。</summary>
    public Guid? MessageId { get; init; }
    /// <summary>终止通知携带删除阶段，独立于已清理的业务数据。</summary>
    public string? Availability { get; init; }
    /// <summary>未读刷新或人类提及。</summary>
    public string Type { get; init; } = "";
}

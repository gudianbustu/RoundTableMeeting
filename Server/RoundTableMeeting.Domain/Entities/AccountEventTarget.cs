namespace RoundTableMeeting.Domain.Entities;

/// <summary>投递给账号订阅的房间事件。</summary>
public sealed class AccountEventTarget : BaseEntity
{
    private AccountEventTarget() { }

    /// <summary>收件顺序，仅供服务端使用。</summary>
    public long Position { get; init; }
    /// <summary>所有目标页面共用的稳定标识。</summary>
    /// <param name="id">收件账号对应的稳定事件标识。</param>
    public AccountEventTarget(Guid id) { ID = id; }
    /// <summary>拥有网页订阅的账号。</summary>
    public Guid UserId { get; init; }
    /// <summary>来源会议。</summary>
    public Guid MeetingId { get; init; }
    /// <summary>接收人的在会身份。</summary>
    public Guid ParticipantId { get; init; }
    /// <summary>产生授权时的成员代次。</summary>
    public long MembershipRevision { get; init; }
    /// <summary>终止通知携带删除阶段，独立于已清理的业务数据。</summary>
    public string? Availability { get; init; }
    /// <summary>账号事件类型。</summary>
    public string Type { get; init; } = "";
}

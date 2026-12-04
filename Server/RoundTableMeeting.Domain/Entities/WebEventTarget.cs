namespace RoundTableMeeting.Domain.Entities;

/// <summary>在业务事务内保存的网页收件人及授权读取引用。</summary>
public sealed class WebEventTarget : BaseEntity
{
    /// <summary>内部派发游标，不对网页公开全库顺序。</summary>
    public long Position { get; private set; }
    /// <summary>所属会议。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>已提交的来源事实。</summary>
    public Guid SourceId { get; private set; }
    /// <summary>有权接收此输出的成员。</summary>
    public Guid ReceiverId { get; private set; }
    /// <summary>产生输出时的成员代次。</summary>
    public long MembershipRevision { get; private set; }
    /// <summary>接收端操作。</summary>
    public string Type { get; private set; } = "";
    /// <summary>需要显示的消息或成员标识。</summary>
    public Guid SubjectId { get; private set; }
    /// <summary>状态变化发布时为本身份生成的载荷，网页重连先恢复当前状态快照。</summary>
    public string? StatePayload { get; private set; }

    /// <summary>保存已确定受众的派生事件。</summary>
    /// <param name="meetingId">会议。</param>
    /// <param name="sourceId">来源事实。</param>
    /// <param name="receiverId">接收成员。</param>
    /// <param name="revision">当前成员代次。</param>
    /// <param name="type">网页操作。</param>
    /// <param name="subjectId">授权业务引用。</param>
    /// <param name="eventId">可重投的事件标识。</param>
    /// <returns>待保存的目标。</returns>
    /// <param name="statePayload">状态类通知的授权载荷。</param>
    public static WebEventTarget Create(Guid meetingId, Guid sourceId, Guid receiverId, long revision, string type, Guid subjectId, Guid eventId, string? statePayload = null)
        => new() { ID = eventId, MeetingId = meetingId, SourceId = sourceId, ReceiverId = receiverId,
            MembershipRevision = revision, Type = type, SubjectId = subjectId, StatePayload = statePayload };
}

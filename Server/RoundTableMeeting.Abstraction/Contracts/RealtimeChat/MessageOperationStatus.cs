namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>消息操作状态的取值。</summary>
public enum MessageOperationStatus {
    /// <summary>记录已创建。</summary>
    Created,
    /// <summary>是否为幂等重放。</summary>
    Replayed,
    /// <summary>操作成功。</summary>
    Success,
    /// <summary>同一提交标识对应的内容不一致。</summary>
    SubmissionMismatch,
    /// <summary>找不到目标会议。</summary>
    MeetingNotFound,
    /// <summary>会议正在删除。</summary>
    MeetingDeleting,
    /// <summary>会议已被删除。</summary>
    MeetingDeleted,
    /// <summary>当前请求未通过身份验证。</summary>
    Unauthenticated,
    /// <summary>输入未通过校验。</summary>
    ValidationFailed,
    /// <summary>操作与现有状态冲突。</summary>
    Conflict,
    /// <summary>该身份已离开会议。</summary>
    MembershipLeft,
    /// <summary>指定消息不存在或当前身份不可见。</summary>
    MessageNotFound,
    /// <summary>无法向该接收者投递消息。</summary>
    RecipientUnavailable,
    /// <summary>回复与原消息的可见范围不匹配。</summary>
    ReplyScopeMismatch,
    /// <summary>附件不存在或当前参会者无法访问。</summary>
    AttachmentUnavailable,
    /// <summary>当前讨论已结束。</summary>
    DiscussionEnded,
    /// <summary>此操作需要指定被回复的消息。</summary>
    ReplyReferenceRequired }

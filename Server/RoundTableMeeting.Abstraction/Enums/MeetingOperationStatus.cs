namespace RoundTableMeeting.Abstraction.Enums;
/// <summary>会议操作状态的取值。</summary>
public enum MeetingOperationStatus {
    /// <summary>操作成功。</summary>
    Success,
    /// <summary>记录已创建。</summary>
    Created,
    /// <summary>是否为幂等重放。</summary>
    Replayed,
    /// <summary>同一创建请求携带的会议信息不一致。</summary>
    CreationRequestMismatch,
    /// <summary>此创建请求已使用。</summary>
    CreationRequestConsumed,
    /// <summary>该身份已经是会议成员。</summary>
    AlreadyMember,
    /// <summary>显示名已被占用。</summary>
    DisplayNameTaken,
    /// <summary>加入会议时发生身份或连接冲突。</summary>
    JoinConflict,
    /// <summary>找不到目标会议。</summary>
    MeetingNotFound,
    /// <summary>会议正在删除。</summary>
    MeetingDeleting,
    /// <summary>会议已被删除。</summary>
    MeetingDeleted,
    /// <summary>已接受请求。</summary>
    Accepted,
    /// <summary>会议正在处理其他操作，暂时无法删除。</summary>
    DeleteBusy,
    /// <summary>此操作仅允许会议创建者执行。</summary>
    CreatorRequired,
    /// <summary>创建者不能离开自己的会议。</summary>
    CreatorCannotLeave,
    /// <summary>该身份已离开会议。</summary>
    MembershipLeft,
    /// <summary>当前请求未通过身份验证。</summary>
    Unauthenticated,
    /// <summary>输入未通过校验。</summary>
    ValidationFailed }

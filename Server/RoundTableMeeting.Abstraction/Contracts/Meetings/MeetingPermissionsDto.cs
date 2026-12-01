namespace RoundTableMeeting.Abstraction.Contracts.Meetings;

/// <summary>描述会议权限的数据。</summary>
/// <param name="CanReadHistory">当前参会者能否查阅历史消息。</param>
/// <param name="CanSend">当前参会者能否发送消息。</param>
/// <param name="CanSubscribe">当前连接能否订阅会议事件。</param>
/// <param name="CanInvite">当前用户能否发出邀请。</param>
/// <param name="CanEdit">当前用户能否修改会议信息。</param>
/// <param name="CanDelete">当前用户能否删除会议。</param>
/// <param name="CanLeave">当前身份能否离会。</param>
/// <param name="VisibleThroughSequence">成员可见的最后序号。</param>
/// <param name="MembershipRevision">成员关系修订号。</param>
public sealed record MeetingPermissionsDto(bool CanReadHistory, bool CanSend, bool CanSubscribe, bool CanInvite, bool CanEdit, bool CanDelete, bool CanLeave, long? VisibleThroughSequence, long MembershipRevision);

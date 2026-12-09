namespace RoundTableMeeting.Scene.Sdk;

/// <summary>场景动作所在房间的一位在会成员。</summary>
/// <param name="ParticipantId">本场成员标识。</param>
/// <param name="DisplayName">当前会议昵称。</param>
/// <param name="Type">成员类型。</param>
public sealed record SceneMember(Guid ParticipantId, string DisplayName, SceneMemberType Type);

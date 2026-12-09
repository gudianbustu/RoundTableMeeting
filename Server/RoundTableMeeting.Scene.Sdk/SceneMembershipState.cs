namespace RoundTableMeeting.Scene.Sdk;

/// <summary>场景可见的房间成员关系，与实时在线状态独立。</summary>
public enum SceneMembershipState
{
    /// <summary>当前在会。</summary>
    Joined,
    /// <summary>已离场。</summary>
    Left
}

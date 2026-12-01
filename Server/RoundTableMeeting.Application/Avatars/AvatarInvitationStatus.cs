namespace RoundTableMeeting.Application.Avatars;

/// <summary>头像邀请的签发结果。</summary>
public enum AvatarInvitationStatus
{
    /// <summary>邀请已保存，可以返回密钥。</summary>
    Issued,
    /// <summary>用户无权在此会议签发邀请。</summary>
    Forbidden,
    /// <summary>显示名不符合长度要求。</summary>
    InvalidName,
    /// <summary>指定的公开头像不存在。</summary>
    AvatarNotFound
}

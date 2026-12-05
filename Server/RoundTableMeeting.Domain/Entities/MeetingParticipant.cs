using System.Text;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>会议中的参会身份及成员状态。</summary>
public sealed class MeetingParticipant : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>用户标识。</summary>
    public Guid? UserId { get; private set; }
    /// <summary>参会者类型。</summary>
    public ParticipantType ParticipantType { get; private set; }
    /// <summary>显示名。</summary>
    public string DisplayName { get; private set; } = string.Empty;
    /// <summary>规范化的显示名。</summary>
    public string NormalizedDisplayName { get; private set; } = string.Empty;
    /// <summary>本账号当前会议目录中的自定义位置。</summary>
    public int? DirectoryPosition { get; private set; }
    /// <summary>加入时间（UTC）。</summary>
    public DateTimeOffset JoinedAtUtc { get; private set; }
    /// <summary>成员关系状态。</summary>
    public MeetingMembershipState MembershipState { get; private set; } = MeetingMembershipState.Joined;
    /// <summary>已离开会议截止序号（含）。</summary>
    public long? LeftThroughSequence { get; private set; }
    /// <summary>成员离场代次，主动退出和被移除都会使旧房间凭据失效。</summary>
    public long RemovalEpoch { get; private set; }
    /// <summary>成员关系修订号。</summary>
    public long MembershipRevision { get; private set; } = 1;

    /// <summary>是否已从历史列表隐藏。</summary>
    public bool HiddenFromHistory { get; private set; }

    /// <summary>从用户的历史会议列表中隐藏会议。</summary>
    public void HideFromHistory()
    {
        if (MembershipState != MeetingMembershipState.Left) throw new InvalidOperationException("Only a left meeting can be hidden.");
        HiddenFromHistory = true;
    }

    /// <summary>让当前参会者退出会议。</summary>
    /// <param name="visibleThroughSequence">成员可见的最后序号。</param>
    public void Leave(long visibleThroughSequence)
    {
        if (visibleThroughSequence < 0) throw new ArgumentOutOfRangeException(nameof(visibleThroughSequence));
        if (MembershipState == MeetingMembershipState.Left) return;
        MembershipState = MeetingMembershipState.Left;
        PluginMode = null; PluginSeenAt = null; AgentRequest = null; AgentRequestId = null;
        RemovalEpoch++;
        LeftThroughSequence = visibleThroughSequence;
        MembershipRevision++;
    }

    /// <summary>将参会身份标记为被移除并更新成员状态。</summary>
    /// <param name="visibleThroughSequence">成员可见的最后序号。</param>
    public void Remove(long visibleThroughSequence)
    {
        if (MembershipState == MeetingMembershipState.Left) return;
        Leave(visibleThroughSequence);
    }

    /// <summary>恢复参会者的会议成员身份。</summary>
    public void Rejoin()
    {
        if (MembershipState == MeetingMembershipState.Joined) return;
        MembershipState = MeetingMembershipState.Joined;
        HiddenFromHistory = false;
        LeftThroughSequence = null;
        MembershipRevision++;
    }

    /// <summary>初始化会议中的参会身份及成员状态。</summary>
    public MeetingParticipant() { }
    /// <summary>签发邀请的账号，历史成员为空。</summary>
    public Guid? InviterUserId { get; private set; }
    /// <summary>插件最近确认的参会模式。</summary>
    public string? PluginMode { get; private set; }
    /// <summary>插件上次连接时间，用于判断能否切换模式。</summary>
    public DateTimeOffset? PluginSeenAt { get; private set; }
    /// <summary>等待执行的操作。</summary>
    public string? AgentRequest { get; private set; }
    /// <summary>待执行操作的唯一标识，防止过期确认。</summary>
    public Guid? AgentRequestId { get; private set; }

    /// <summary>判断当前用户能否管理此 Agent。</summary>
    /// <param name="user">当前用户。</param>
    /// <param name="creator">会议创建者。</param>
    /// <returns>用户是否有管理权限。</returns>
    public bool CanManageAgent(Guid user, Guid creator) =>
        ParticipantType == ParticipantType.Agent && MembershipState == MeetingMembershipState.Joined
        && (user == creator || user == InviterUserId);

    /// <summary>登记一个等待宿主执行的操作。</summary>
    /// <param name="action">目标操作。</param>
    public void RequestAgentAction(string action)
    {
        AgentRequest = action;
        AgentRequestId = Guid.NewGuid();
    }

    /// <summary>更新插件状态并确认匹配的模式切换请求。</summary>
    /// <param name="mode">实际模式。</param>
    /// <param name="acknowledged">本次确认的标识。</param>
    /// <param name="now">当前时间。</param>
    public void ReportPluginMode(string mode, Guid? acknowledged, DateTimeOffset now)
    {
        PluginMode ??= mode;
        PluginSeenAt = now;
        if (acknowledged.HasValue && acknowledged == AgentRequestId && AgentRequest == mode)
        {
            PluginMode = mode;
            AgentRequest = null;
            AgentRequestId = null;
        }
    }
    private MeetingParticipant(Guid meetingId, Guid? userId, ParticipantType type, string displayName, DateTimeOffset joinedAtUtc)
    {
        if (meetingId == Guid.Empty) throw new ArgumentException("Meeting is required.", nameof(meetingId));
        if (type == ParticipantType.Human && (!userId.HasValue || userId.Value == Guid.Empty)) throw new ArgumentException("Human participant requires a user.", nameof(userId));
        if (type == ParticipantType.Agent && userId.HasValue) throw new ArgumentException("Agent participant cannot have a user.", nameof(userId));
        Rename(displayName);
        MeetingId = meetingId; UserId = userId; ParticipantType = type; JoinedAtUtc = joinedAtUtc;
    }
    /// <summary>修改显示名称。</summary>
    /// <param name="displayName">显示名。</param>
    public void Rename(string displayName)
    {
        var normalized = NormalizeDisplayName(displayName);
        var key = normalized.ToUpperInvariant();
        if (key.Length > 128) throw new ArgumentException("Normalized participant name is too long.", nameof(displayName));
        DisplayName = normalized;
        NormalizedDisplayName = key;
    }

    /// <summary>创建真人参会者身份。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="userId">用户标识。</param>
    /// <param name="displayName">显示名。</param>
    /// <param name="joinedAtUtc">加入时间（UTC）。</param>
    /// <returns>会议中的参会身份及成员状态。</returns>
    public static MeetingParticipant CreateHuman(Guid meetingId, Guid userId, string displayName, DateTimeOffset joinedAtUtc)
        => new(meetingId, userId, ParticipantType.Human, displayName, joinedAtUtc);
    /// <summary>创建 Agent 参会者身份。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="displayName">显示名。</param>
    /// <param name="joinedAtUtc">加入时间（UTC）。</param>
    /// <returns>会议中的参会身份及成员状态。</returns>
    /// <param name="inviterUserId">签发邀请的账号。</param>
    public static MeetingParticipant CreateAgent(Guid meetingId, string displayName, DateTimeOffset joinedAtUtc, Guid? inviterUserId = null)
        => new(meetingId, null, ParticipantType.Agent, displayName, joinedAtUtc) { InviterUserId = inviterUserId };
    /// <summary>校验并规范化参会显示名。</summary>
    /// <param name="value">需要规范化的显示名。</param>
    /// <returns>规范化后的显示名。</returns>
    public static string NormalizeDisplayName(string value)
    {
        var normalized = (value ?? string.Empty).Trim().Normalize(NormalizationForm.FormC);
        if (normalized.Length is < 1 or > 64) throw new ArgumentException("Participant name length is invalid.", nameof(value));
        return normalized;
    }
}

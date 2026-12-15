using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Abstraction.Contracts.Meetings;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>对端要处理的命令。</summary>
/// <param name="Room">房间。</param>
/// <param name="DisplayName">显示名。</param>
/// <param name="SignedInvitation">目标站点签发的邀请。</param>
/// <param name="AdmissionSession">入口宿主为该会话邀请派生的重试标识。</param>
/// <param name="ListenMode">监听模式（如 wakeup）。</param>
public sealed record PeerCommand(string? Room = null, string? DisplayName = null, string? SignedInvitation = null,
    Guid? AdmissionSession = null, string? ListenMode = null)
{
    /// <summary>场景操作的代次、名称和参数。</summary>
    public SceneOperation? SceneAction { get; init; }
    /// <summary>只探测待办，不领取。</summary>
    public bool Preview { get; init; }
    /// <summary>原生等待重试使用的调用编号。</summary>
    public int? WaitAttempt { get; init; }
    /// <summary>待确认的投递。</summary>
    public Guid? EventId { get; init; }
}

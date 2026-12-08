using System.ComponentModel.DataAnnotations;
namespace RoundTableMeeting.Application.RealtimeChat;

/// <summary>配置实时聊天的运行参数。</summary>
public sealed class RealtimeChatOptions
{
    /// <summary>从配置中读取本组选项时使用的节名称。</summary>
    public const string SectionName = "RealtimeChat";
    /// <summary>等待会议关闭的最长时间（秒）。</summary>
    [Range(1, 60)] public int GateCloseTimeoutSeconds { get; set; } = 5;
    /// <summary>连接断开后宣布离线前的宽限时间（秒）。</summary>
    [Range(1, 60)] public int PresenceDisconnectGraceSeconds { get; set; } = 5;
}

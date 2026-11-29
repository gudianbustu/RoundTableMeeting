using System.ComponentModel.DataAnnotations;
namespace RoundTableMeeting.Application.RealtimeChat;

/// <summary>配置消息消息发送频率限制配置的运行参数。</summary>
public sealed class MessageSendRateLimitOptions
{
    /// <summary>窗口秒数。</summary>
    [Range(1, 3600)] public int WindowSeconds { get; set; } = 60;
    /// <summary>每个用户最大返回条数。</summary>
    [Range(1, int.MaxValue)] public int PerUserLimit { get; set; } = 120;
    /// <summary>每个参会者最大返回条数。</summary>
    [Range(1, int.MaxValue)] public int PerParticipantLimit { get; set; } = 60;
    /// <summary>每个来源最大返回条数。</summary>
    [Range(1, int.MaxValue)] public int PerSourceLimit { get; set; } = 200;
}

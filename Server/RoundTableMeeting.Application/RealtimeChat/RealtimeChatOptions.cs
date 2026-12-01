using System.ComponentModel.DataAnnotations;
namespace RoundTableMeeting.Application.RealtimeChat;

/// <summary>配置实时聊天的运行参数。</summary>
public sealed class RealtimeChatOptions
{
    /// <summary>从配置中读取本组选项时使用的节名称。</summary>
    public const string SectionName = "RealtimeChat";
    /// <summary>正文允许的最大长度。</summary>
    [Range(1, 1_000_000)] public int MaxContentLength { get; set; } = 1000000;
    /// <summary>默认历史分页条数。</summary>
    [Range(1, 200)] public int HistoryPageSize { get; set; } = 100;
    /// <summary>历史分页允许的最大条数。</summary>
    [Range(1, 200)] public int MaxHistoryPageSize { get; set; } = 200;
    /// <summary>等待会议关闭的最长时间（秒）。</summary>
    [Range(1, 60)] public int GateCloseTimeoutSeconds { get; set; } = 5;
    /// <summary>连接断开后宣布离线前的宽限时间（秒）。</summary>
    [Range(1, 60)] public int PresenceDisconnectGraceSeconds { get; set; } = 5;
    /// <summary>每批最多处理的事件投递数。</summary>
    [Range(1, 500)] public int EventDispatcherBatchSize { get; set; } = 50;
    /// <summary>事件处理租约的有效期（秒）。</summary>
    [Range(1, 300)] public int EventLeaseSeconds { get; set; } = 30;
    /// <summary>首次重试的基础延迟（秒）。</summary>
    [Range(1, 300)] public int EventRetryBaseSeconds { get; set; } = 2;
    /// <summary>两次重试之间的最大间隔（秒）。</summary>
    [Range(1, 3600)] public int EventRetryMaxSeconds { get; set; } = 300;
    /// <summary>事件投递触发告警的尝试次数。</summary>
    [Range(1, 100)] public int EventRetryAlertAfterAttempts { get; set; } = 10;
    /// <summary>消息发送频率限制配置。</summary>
    public MessageSendRateLimitOptions SendRateLimit { get; set; } = new();
}

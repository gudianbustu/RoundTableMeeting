using System.ComponentModel.DataAnnotations;

namespace RoundTableMeeting.Application.AgentCollaboration;

/// <summary>配置Agent协作的运行参数。</summary>
public sealed class AgentCollaborationOptions
{
	/// <summary>从配置中读取本组选项时使用的节名称。</summary>
	public const string SectionName = "AgentCollaboration";

	/// <summary>统计加入请求的时间窗口（秒）。</summary>
	[Range(1, 86400)]
	public int JoinRateLimitWindowSeconds { get; set; } = 300;

	/// <summary>每个请求来源在限流窗口内允许的最大加入次数。</summary>
	[Range(1, int.MaxValue)]
	public int JoinRateLimitPerSource { get; set; } = 100;

	/// <summary>每个入会码在限流窗口内允许的最大加入次数。</summary>
	[Range(1, int.MaxValue)]
	public int JoinRateLimitPerMeetingCode { get; set; } = 30;

	/// <summary>每个显示名在限流窗口内允许的最大加入次数。</summary>
	[Range(1, int.MaxValue)]
	public int JoinRateLimitPerName { get; set; } = 30;

	/// <summary>每个连接在限流窗口内可申请加入的最大次数。</summary>
	[Range(1, int.MaxValue)]
	public int JoinRateLimitPerConnection { get; set; } = 10;

    /// <summary>检查失效连接的时间间隔（秒）。</summary>
    [Range(1, int.MaxValue)]
    public int RecoveryScanIntervalSeconds { get; set; } = 5;
}

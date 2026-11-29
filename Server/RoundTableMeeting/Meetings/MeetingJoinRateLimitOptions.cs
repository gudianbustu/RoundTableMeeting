using System.ComponentModel.DataAnnotations;

namespace RoundTableMeeting.Meetings;

/// <summary>配置会议加入频率限制的运行参数。</summary>
public sealed class MeetingJoinRateLimitOptions
{
    /// <summary>从配置中读取本组选项时使用的节名称。</summary>
    public const string SectionName = "MeetingJoinRateLimit";
    /// <summary>窗口秒数。</summary>
    [Range(1, int.MaxValue)] public int WindowSeconds { get; set; } = 300;
    /// <summary>每个用户最大返回条数。</summary>
    [Range(1, int.MaxValue)] public int PerUserLimit { get; set; } = 30;
    /// <summary>每个来源最大返回条数。</summary>
    [Range(1, int.MaxValue)] public int PerSourceLimit { get; set; } = 100;
}

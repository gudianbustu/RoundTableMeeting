using System.ComponentModel.DataAnnotations;

namespace RoundTableMeeting.Application.AgentCollaboration;

public sealed class AgentCollaborationOptions
{
	public const string SectionName = "AgentCollaboration";

	[Range(1, 86400)]
	public int JoinRateLimitWindowSeconds { get; set; } = 300;

	[Range(1, int.MaxValue)]
	public int JoinRateLimitPerSource { get; set; } = 100;

	[Range(1, int.MaxValue)]
	public int JoinRateLimitPerMeetingCode { get; set; } = 30;

	[Range(1, int.MaxValue)]
	public int JoinRateLimitPerName { get; set; } = 30;

	[Range(1, int.MaxValue)]
	public int JoinRateLimitPerConnection { get; set; } = 10;

    [Range(1, int.MaxValue)]
    public int RecoveryScanIntervalSeconds { get; set; } = 5;
}

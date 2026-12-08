using System;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>Agent 在会议中持久化的连接和活动位置。</summary>
public sealed partial class AgentContextCursor : BaseEntity
{
	private const long MaximumSequence = 9007199254740991L;

	/// <summary>会议标识。</summary>
	public Guid MeetingId { get; private set; }

	/// <summary>参会者标识。</summary>
	public Guid ParticipantId { get; private set; }

	/// <summary>最后更新时间（UTC）。</summary>
	public DateTimeOffset UpdatedAtUtc { get; private set; }

	/// <summary>初始化Agent 在会议中持久化的连接和活动位置。</summary>
	public AgentContextCursor()
	{
	}

	private AgentContextCursor(Guid meetingId, Guid participantId, DateTimeOffset updatedAtUtc)
	{
		if (meetingId == Guid.Empty)
		{
			throw new ArgumentException("Meeting is required.", "meetingId");
		}
		if (participantId == Guid.Empty)
		{
			throw new ArgumentException("Participant is required.", "participantId");
		}
		MeetingId = meetingId;
		ParticipantId = participantId;
        ActivityChangedAtUtc = updatedAtUtc;
		UpdatedAtUtc = updatedAtUtc;
	}

	/// <summary>创建记录。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="participantId">参会者标识。</param>
	/// <param name="updatedAtUtc">最后更新时间（UTC）。</param>
	/// <returns>Agent 在会议中持久化的连接和活动位置。</returns>
	public static AgentContextCursor Create(Guid meetingId, Guid participantId, DateTimeOffset updatedAtUtc)
	{
		return new AgentContextCursor(meetingId, participantId, updatedAtUtc);
	}

	private void EnsureUpdateTime(DateTimeOffset value)
	{
		if (value < UpdatedAtUtc)
		{
			throw new ArgumentOutOfRangeException("value");
		}
	}

}

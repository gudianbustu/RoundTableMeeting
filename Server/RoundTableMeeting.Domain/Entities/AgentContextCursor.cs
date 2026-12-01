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

	/// <summary>已投递截止序号（含）。</summary>
	public long DeliveredThroughSequence { get; private set; }

	/// <summary>已分配到的最后消息序号。</summary>
	public long AllocatedThroughSequence { get; private set; }

	/// <summary>最后更新时间（UTC）。</summary>
	public DateTimeOffset UpdatedAtUtc { get; private set; }

	/// <summary>初始化Agent 在会议中持久化的连接和活动位置。</summary>
	public AgentContextCursor()
	{
	}

	private AgentContextCursor(Guid meetingId, Guid participantId, long allocatedThroughSequence, DateTimeOffset updatedAtUtc)
	{
		if (meetingId == Guid.Empty)
		{
			throw new ArgumentException("Meeting is required.", "meetingId");
		}
		if (participantId == Guid.Empty)
		{
			throw new ArgumentException("Participant is required.", "participantId");
		}
		EnsureSequence(allocatedThroughSequence, "allocatedThroughSequence");
		MeetingId = meetingId;
		ParticipantId = participantId;
		DeliveredThroughSequence = 0L;
		AllocatedThroughSequence = allocatedThroughSequence;
        FirstJoinSnapshotSequence = allocatedThroughSequence;
        ActivityChangedAtUtc = updatedAtUtc;
		UpdatedAtUtc = updatedAtUtc;
	}

	/// <summary>创建记录。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="participantId">参会者标识。</param>
	/// <param name="allocatedThroughSequence">已分配到的最后消息序号。</param>
	/// <param name="updatedAtUtc">最后更新时间（UTC）。</param>
	/// <returns>Agent 在会议中持久化的连接和活动位置。</returns>
	public static AgentContextCursor Create(Guid meetingId, Guid participantId, long allocatedThroughSequence, DateTimeOffset updatedAtUtc)
	{
		return new AgentContextCursor(meetingId, participantId, allocatedThroughSequence, updatedAtUtc);
	}

	/// <summary>推进已分配的消息序号上界。</summary>
	/// <param name="sequence">序号。</param>
	/// <param name="updatedAtUtc">最后更新时间（UTC）。</param>
	/// <returns>成功完成推进已分配的消息序号上界时为 true。</returns>
	public bool AdvanceAllocatedThrough(long sequence, DateTimeOffset updatedAtUtc)
	{
		EnsureSequence(sequence, "sequence");
		if (sequence < AllocatedThroughSequence)
		{
			throw new InvalidOperationException("The allocated cursor cannot move backwards.");
		}
		if (sequence == AllocatedThroughSequence)
		{
			return false;
		}
		EnsureUpdateTime(updatedAtUtc);
		AllocatedThroughSequence = sequence;
		UpdatedAtUtc = updatedAtUtc;
		return true;
	}

	/// <summary>推进已投递的消息序号上界。</summary>
	/// <param name="sequence">序号。</param>
	/// <param name="updatedAtUtc">最后更新时间（UTC）。</param>
	/// <returns>成功完成推进已投递的消息序号上界时为 true。</returns>
	public bool AdvanceDeliveredThrough(long sequence, DateTimeOffset updatedAtUtc)
	{
		EnsureSequence(sequence, "sequence");
		if (sequence < DeliveredThroughSequence)
		{
			throw new InvalidOperationException("The delivered cursor cannot move backwards.");
		}
		if (sequence > AllocatedThroughSequence)
		{
			throw new InvalidOperationException("The delivered cursor cannot exceed the allocated cursor.");
		}
		if (sequence == DeliveredThroughSequence)
		{
			return false;
		}
		EnsureUpdateTime(updatedAtUtc);
		DeliveredThroughSequence = sequence;
		UpdatedAtUtc = updatedAtUtc;
		return true;
	}

	private void EnsureUpdateTime(DateTimeOffset value)
	{
		if (value < UpdatedAtUtc)
		{
			throw new ArgumentOutOfRangeException("value");
		}
	}

	private static void EnsureSequence(long value, string parameterName)
	{
		if ((value < 0 || value > 9007199254740991L) ? true : false)
		{
			throw new ArgumentOutOfRangeException(parameterName);
		}
	}
}

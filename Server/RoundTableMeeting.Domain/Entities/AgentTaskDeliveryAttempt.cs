using System;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>一次 Agent 任务投递的持久化记录。</summary>
public sealed partial class AgentTaskDeliveryAttempt : BaseEntity
{
	private const long MaximumSequence = 9007199254740991L;

	/// <summary>任务标识。</summary>
	public Guid TaskId { get; private set; }

	/// <summary>连接会话标识。</summary>
	public Guid ConnectionSessionId { get; private set; }

	/// <summary>会议标识。</summary>
	public Guid MeetingId { get; private set; }

	/// <summary>候选首个序号。</summary>
	public long CandidateFirstSequence { get; private set; }

	/// <summary>候选最后一个序号。</summary>
	public long CandidateLastSequence { get; private set; }

	/// <summary>已投递首个序号。</summary>
	public long? DeliveredFirstSequence { get; private set; }

	/// <summary>已投递最后一个序号。</summary>
	public long? DeliveredLastSequence { get; private set; }

	/// <summary>声明的上下文字符数上限。</summary>
	public int DeclaredContextCharacterLimit { get; private set; }

	/// <summary>已投递字符数量。</summary>
	public int DeliveredCharacterCount { get; private set; }

	/// <summary>返回的内容是否已截断。</summary>
	public bool Truncated { get; private set; }

	/// <summary>内容是否超出限制。</summary>
	public bool OverLimit { get; private set; }

	/// <summary>返回的内容是否已截断消息数量。</summary>
	public int TruncatedMessageCount { get; private set; }

	/// <summary>状态。</summary>
	public AgentTaskDeliveryAttemptState State { get; private set; }

	/// <summary>创建时间（UTC）。</summary>
	public DateTimeOffset CreatedAtUtc { get; private set; }

	/// <summary>投递时间（UTC）。</summary>
	public DateTimeOffset? DeliveredAtUtc { get; private set; }

	/// <summary>初始化一次 Agent 任务投递的持久化记录。</summary>
	public AgentTaskDeliveryAttempt()
	{
	}

	private AgentTaskDeliveryAttempt(Guid taskId, Guid connectionSessionId, Guid meetingId, long candidateFirstSequence, long candidateLastSequence, int declaredContextCharacterLimit, int deliveredCharacterCount, bool truncated, bool overLimit, int truncatedMessageCount, DateTimeOffset createdAtUtc)
	{
		if (taskId == Guid.Empty)
		{
			throw new ArgumentException("Task is required.", "taskId");
		}
		if (connectionSessionId == Guid.Empty)
		{
			throw new ArgumentException("Connection session is required.", "connectionSessionId");
		}
		if (meetingId == Guid.Empty)
		{
			throw new ArgumentException("Meeting is required.", "meetingId");
		}
		if (candidateFirstSequence < 1 || candidateFirstSequence > candidateLastSequence || candidateLastSequence > 9007199254740991L)
		{
			throw new ArgumentOutOfRangeException("candidateFirstSequence");
		}
		if (declaredContextCharacterLimit < 1)
		{
			throw new ArgumentOutOfRangeException("declaredContextCharacterLimit");
		}
		if (deliveredCharacterCount < 0)
		{
			throw new ArgumentOutOfRangeException("deliveredCharacterCount");
		}
		if (truncatedMessageCount < 0)
		{
			throw new ArgumentOutOfRangeException("truncatedMessageCount");
		}
		if (truncated != truncatedMessageCount > 0)
		{
			throw new ArgumentException("Truncation metadata is inconsistent.", "truncated");
		}
		if (overLimit != deliveredCharacterCount > declaredContextCharacterLimit)
		{
			throw new ArgumentException("Over-limit metadata is inconsistent.", "overLimit");
		}
		TaskId = taskId;
		ConnectionSessionId = connectionSessionId;
		MeetingId = meetingId;
		CandidateFirstSequence = candidateFirstSequence;
		CandidateLastSequence = candidateLastSequence;
		DeclaredContextCharacterLimit = declaredContextCharacterLimit;
		DeliveredCharacterCount = deliveredCharacterCount;
		Truncated = truncated;
		OverLimit = overLimit;
		TruncatedMessageCount = truncatedMessageCount;
		State = AgentTaskDeliveryAttemptState.Prepared;
		CreatedAtUtc = createdAtUtc;
	}

	/// <summary>创建记录。</summary>
	/// <param name="taskId">任务标识。</param>
	/// <param name="connectionSessionId">连接会话标识。</param>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="candidateFirstSequence">候选首个序号。</param>
	/// <param name="candidateLastSequence">候选最后一个序号。</param>
	/// <param name="declaredContextCharacterLimit">声明的上下文字符数上限。</param>
	/// <param name="deliveredCharacterCount">已投递字符数量。</param>
	/// <param name="truncated">返回的内容是否已截断。</param>
	/// <param name="overLimit">内容是否超出限制。</param>
	/// <param name="truncatedMessageCount">返回的内容是否已截断消息数量。</param>
	/// <param name="createdAtUtc">创建时间（UTC）。</param>
	/// <returns>一次 Agent 任务投递的持久化记录。</returns>
	public static AgentTaskDeliveryAttempt Create(Guid taskId, Guid connectionSessionId, Guid meetingId, long candidateFirstSequence, long candidateLastSequence, int declaredContextCharacterLimit, int deliveredCharacterCount, bool truncated, bool overLimit, int truncatedMessageCount, DateTimeOffset createdAtUtc)
	{
		return new AgentTaskDeliveryAttempt(taskId, connectionSessionId, meetingId, candidateFirstSequence, candidateLastSequence, declaredContextCharacterLimit, deliveredCharacterCount, truncated, overLimit, truncatedMessageCount, createdAtUtc);
	}

	/// <summary>将任务标记为已投递。</summary>
	/// <param name="deliveredFirstSequence">已投递首个序号。</param>
	/// <param name="deliveredLastSequence">已投递最后一个序号。</param>
	/// <param name="deliveredAtUtc">投递时间（UTC）。</param>
	public void MarkDelivered(long deliveredFirstSequence, long deliveredLastSequence, DateTimeOffset deliveredAtUtc)
	{
		if (State != AgentTaskDeliveryAttemptState.Prepared)
		{
			throw new InvalidOperationException("The delivery attempt is not prepared.");
		}
		if (deliveredFirstSequence < CandidateFirstSequence || deliveredFirstSequence > deliveredLastSequence || deliveredLastSequence > CandidateLastSequence)
		{
			throw new ArgumentOutOfRangeException("deliveredFirstSequence");
		}
		if (deliveredAtUtc < CreatedAtUtc)
		{
			throw new ArgumentOutOfRangeException("deliveredAtUtc");
		}
		DeliveredFirstSequence = deliveredFirstSequence;
		DeliveredLastSequence = deliveredLastSequence;
		DeliveredAtUtc = deliveredAtUtc;
		State = AgentTaskDeliveryAttemptState.Delivered;
	}
}

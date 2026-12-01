using System;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>Agent回复任务。</summary>
public sealed partial class AgentReplyTask : BaseEntity
{
	private const long MaximumSequence = 9007199254740991L;

	/// <summary>会议标识。</summary>
	public Guid MeetingId { get; private set; }

	/// <summary>Agent 的参会者标识。</summary>
	public Guid AgentParticipantId { get; private set; }

	/// <summary>触发消息标识。</summary>
	public Guid TriggerMessageId { get; private set; }

	/// <summary>协作链标识。</summary>
	public Guid ChainId { get; private set; }

	/// <summary>上级任务标识。</summary>
	public Guid? ParentTaskId { get; private set; }

	/// <summary>触发序号。</summary>
	public long TriggerSequence { get; private set; }

	/// <summary>触发提及标识。</summary>
	public Guid TriggerMentionId { get; private set; }

	/// <summary>来源发送者类别。</summary>
	public MessageAuthorKind SourceAuthorKind { get; private set; }

	/// <summary>来源参会者标识。</summary>
	public Guid? SourceParticipantId { get; private set; }

	/// <summary>候选范围的起始序号（不含）。</summary>
	public long CandidateFromSequenceExclusive { get; private set; }

	/// <summary>候选范围的截止序号（含）。</summary>
	public long CandidateToSequenceInclusive { get; private set; }

	/// <summary>状态。</summary>
	public AgentReplyTaskState State { get; private set; }

	/// <summary>回复幂等键。</summary>
	public Guid ReplyIdempotencyKey { get; private set; }

	/// <summary>回复消息标识。</summary>
	public Guid? ReplyMessageId { get; private set; }

	/// <summary>失败代码。</summary>
	public string? FailureCode { get; private set; }

	/// <summary>创建时间（UTC）。</summary>
	public DateTimeOffset CreatedAtUtc { get; private set; }

	/// <summary>投递时间（UTC）。</summary>
	public DateTimeOffset? DeliveredAtUtc { get; private set; }

	/// <summary>开始处理的时间（UTC）。</summary>
	public DateTimeOffset? ProcessingAtUtc { get; private set; }

	/// <summary>回复时间（UTC）。</summary>
	public DateTimeOffset? RepliedAtUtc { get; private set; }

	/// <summary>失败时间（UTC）。</summary>
	public DateTimeOffset? FailedAtUtc { get; private set; }

	/// <summary>操作取消的时间（UTC）。</summary>
	public DateTimeOffset? CancelledAtUtc { get; private set; }

	/// <summary>初始化Agent回复任务。</summary>
	public AgentReplyTask()
	{
	}

	private AgentReplyTask(Guid taskId, Guid meetingId, Guid agentParticipantId, Guid triggerMessageId, long triggerSequence, Guid triggerMentionId, MessageAuthorKind sourceAuthorKind, Guid? sourceParticipantId, long candidateFromSequenceExclusive, Guid replyIdempotencyKey, DateTimeOffset createdAtUtc)
	{
		if (taskId == Guid.Empty)
		{
			throw new ArgumentException("Task is required.", "taskId");
		}
		if (meetingId == Guid.Empty)
		{
			throw new ArgumentException("Meeting is required.", "meetingId");
		}
		if (agentParticipantId == Guid.Empty)
		{
			throw new ArgumentException("Agent participant is required.", "agentParticipantId");
		}
		if (triggerMessageId == Guid.Empty)
		{
			throw new ArgumentException("Trigger message is required.", "triggerMessageId");
		}
		if ((triggerSequence < 1 || triggerSequence > 9007199254740991L) ? true : false)
		{
			throw new ArgumentOutOfRangeException("triggerSequence");
		}
		if (triggerMentionId == Guid.Empty)
		{
			throw new ArgumentException("Trigger mention is required.", "triggerMentionId");
		}
		if (candidateFromSequenceExclusive < 0 || candidateFromSequenceExclusive >= triggerSequence)
		{
			throw new ArgumentOutOfRangeException("candidateFromSequenceExclusive");
		}
		if (replyIdempotencyKey == Guid.Empty)
		{
			throw new ArgumentException("Reply idempotency key is required.", "replyIdempotencyKey");
		}
		ValidateSource(sourceAuthorKind, sourceParticipantId);
		base.ID = taskId;
		MeetingId = meetingId;
		AgentParticipantId = agentParticipantId;
		TriggerMessageId = triggerMessageId;
		ChainId = triggerMessageId;
		TriggerSequence = triggerSequence;
		TriggerMentionId = triggerMentionId;
		SourceAuthorKind = sourceAuthorKind;
		SourceParticipantId = sourceParticipantId;
		CandidateFromSequenceExclusive = candidateFromSequenceExclusive;
		CandidateToSequenceInclusive = triggerSequence;
		State = AgentReplyTaskState.Queued;
		ReplyIdempotencyKey = replyIdempotencyKey;
		CreatedAtUtc = createdAtUtc;
	}

	/// <summary>创建记录。</summary>
	/// <param name="taskId">任务标识。</param>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="agentParticipantId">Agent 的参会者标识。</param>
	/// <param name="triggerMessageId">触发消息标识。</param>
	/// <param name="triggerSequence">触发序号。</param>
	/// <param name="triggerMentionId">触发提及标识。</param>
	/// <param name="sourceAuthorKind">来源发送者类别。</param>
	/// <param name="sourceParticipantId">来源参会者标识。</param>
	/// <param name="candidateFromSequenceExclusive">候选范围的起始序号（不含）。</param>
	/// <param name="replyIdempotencyKey">回复幂等键。</param>
	/// <param name="createdAtUtc">创建时间（UTC）。</param>
	/// <returns>Agent回复任务。</returns>
	public static AgentReplyTask Create(Guid taskId, Guid meetingId, Guid agentParticipantId, Guid triggerMessageId, long triggerSequence, Guid triggerMentionId, MessageAuthorKind sourceAuthorKind, Guid? sourceParticipantId, long candidateFromSequenceExclusive, Guid replyIdempotencyKey, DateTimeOffset createdAtUtc)
	{
		if (!Enum.IsDefined(sourceAuthorKind)) throw new ArgumentOutOfRangeException(nameof(sourceAuthorKind));
		if (sourceAuthorKind != MessageAuthorKind.Human)
			throw new ArgumentException("Only Human messages create root tasks; Agent messages require a verified parent.", nameof(sourceAuthorKind));
		return new AgentReplyTask(taskId, meetingId, agentParticipantId, triggerMessageId, triggerSequence, triggerMentionId, sourceAuthorKind, sourceParticipantId, candidateFromSequenceExclusive, replyIdempotencyKey, createdAtUtc);
	}

	/// <summary>将任务标记为已投递。</summary>
	/// <param name="deliveredAtUtc">投递时间（UTC）。</param>
	public void MarkDelivered(DateTimeOffset deliveredAtUtc)
	{
		EnsureState(AgentReplyTaskState.Queued);
		EnsureTime(deliveredAtUtc);
		State = AgentReplyTaskState.Delivered;
		DeliveredAtUtc = deliveredAtUtc;
	}

	/// <summary>将任务转入处理中状态。</summary>
	/// <param name="processingAtUtc">开始处理的时间（UTC）。</param>
	public void MarkProcessing(DateTimeOffset processingAtUtc)
	{
		EnsureState(AgentReplyTaskState.Delivered);
		DateTimeOffset? deliveredAtUtc = DeliveredAtUtc;
		if (processingAtUtc < deliveredAtUtc)
		{
			throw new ArgumentOutOfRangeException("processingAtUtc");
		}
		State = AgentReplyTaskState.Processing;
		ProcessingAtUtc = processingAtUtc;
	}

	/// <summary>保存回复消息标识并将任务标记为已回复。</summary>
	/// <param name="replyMessageId">回复消息标识。</param>
	/// <param name="repliedAtUtc">回复时间（UTC）。</param>
	public void MarkReplied(Guid replyMessageId, DateTimeOffset repliedAtUtc)
	{
		if (replyMessageId == Guid.Empty)
		{
			throw new ArgumentException("Reply message is required.", "replyMessageId");
		}
		EnsureState(AgentReplyTaskState.Processing);
		DateTimeOffset? processingAtUtc = ProcessingAtUtc;
		if (repliedAtUtc < processingAtUtc)
		{
			throw new ArgumentOutOfRangeException("repliedAtUtc");
		}
		State = AgentReplyTaskState.Replied;
		ReplyMessageId = replyMessageId;
		RepliedAtUtc = repliedAtUtc;
	}

	/// <summary>记录任务失败的时间和原因。</summary>
	/// <param name="failureCode">失败代码。</param>
	/// <param name="failedAtUtc">失败时间（UTC）。</param>
	public void MarkFailed(string failureCode, DateTimeOffset failedAtUtc)
	{
		if (string.IsNullOrWhiteSpace(failureCode) || failureCode.Trim().Length > 128)
		{
			throw new ArgumentException("Failure code is invalid.", "failureCode");
		}
		AgentReplyTaskState state = State;
		if (state != AgentReplyTaskState.Queued && state != AgentReplyTaskState.Delivered && state != AgentReplyTaskState.Processing)
		{
			throw new InvalidOperationException("The task cannot fail from its current state.");
		}
		EnsureNotBeforeLatestState(failedAtUtc);
		State = AgentReplyTaskState.Failed;
		FailureCode = failureCode.Trim();
		FailedAtUtc = failedAtUtc;
	}

	/// <summary>取消当前操作。</summary>
	/// <param name="cancelledAtUtc">操作取消的时间（UTC）。</param>
	/// <returns>成功完成取消当前操作时为 true。</returns>
	public bool Cancel(DateTimeOffset cancelledAtUtc)
	{
		AgentReplyTaskState state = State;
		if ((state == AgentReplyTaskState.Replied || state == AgentReplyTaskState.Cancelled) ? true : false)
		{
			return false;
		}
		EnsureNotBeforeLatestState(cancelledAtUtc);
		State = AgentReplyTaskState.Cancelled;
        NextRetryAtUtc = null;
        RetryExhausted = false;
        StopReason = null;
		CancelledAtUtc = cancelledAtUtc;
		return true;
	}

	private void EnsureState(AgentReplyTaskState expected)
	{
		if (State != expected)
		{
			throw new InvalidOperationException($"The task must be {expected}.");
		}
	}

	private void EnsureTime(DateTimeOffset value)
	{
		if (value < CreatedAtUtc)
		{
			throw new ArgumentOutOfRangeException("value");
		}
	}

	private void EnsureNotBeforeLatestState(DateTimeOffset value)
	{
		DateTimeOffset dateTimeOffset = FailedAtUtc ?? ProcessingAtUtc ?? DeliveredAtUtc ?? CreatedAtUtc;
		if (value < dateTimeOffset)
		{
			throw new ArgumentOutOfRangeException("value");
		}
	}

	private static void ValidateSource(MessageAuthorKind kind, Guid? participantId)
	{
		if (!Enum.IsDefined(kind))
		{
			throw new ArgumentOutOfRangeException("kind");
		}
		if ((uint)kind <= 1u)
		{
			if (!participantId.HasValue || participantId.Value == Guid.Empty)
			{
				throw new ArgumentException("Participant source is required.", "participantId");
			}
		}
		else if (participantId.HasValue)
		{
			throw new ArgumentException("System source cannot have a participant.", "participantId");
		}
	}
}

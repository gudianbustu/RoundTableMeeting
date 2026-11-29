using RoundTableMeeting.Domain.AgentCollaboration;
using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>Agent初始上下文投递。</summary>
public sealed class AgentInitialContextDelivery : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>参会者标识。</summary>
    public Guid ParticipantId { get; private set; }
    /// <summary>连接会话标识。</summary>
    public Guid ConnectionSessionId { get; private set; }
    /// <summary>快照序号。</summary>
    public long SnapshotSequence { get; private set; }
    /// <summary>候选首个序号。</summary>
    public long? CandidateFirstSequence { get; private set; }
    /// <summary>候选最后一个序号。</summary>
    public long? CandidateLastSequence { get; private set; }
    /// <summary>已投递首个序号。</summary>
    public long? DeliveredFirstSequence { get; private set; }
    /// <summary>已投递最后一个序号。</summary>
    public long? DeliveredLastSequence { get; private set; }
    /// <summary>声明的字符最大返回条数。</summary>
    public int DeclaredCharacterLimit { get; private set; }
    /// <summary>已投递字符数量。</summary>
    public int DeliveredCharacterCount { get; private set; }
    /// <summary>返回的内容是否已截断。</summary>
    public bool Truncated { get; private set; }
    /// <summary>内容是否超出限制。</summary>
    public bool OverLimit { get; private set; }
    /// <summary>返回的内容是否已截断消息数量。</summary>
    public int TruncatedMessageCount { get; private set; }
    /// <summary>上下文格式版本。</summary>
    public string ContextFormatVersion { get; private set; } = string.Empty;
    /// <summary>状态。</summary>
    public InitialContextState State { get; private set; }
    /// <summary>创建时间（UTC）。</summary>
    public DateTimeOffset CreatedAtUtc { get; private set; }
    /// <summary>确认时间（UTC）。</summary>
    public DateTimeOffset? ConfirmedAtUtc { get; private set; }

    private AgentInitialContextDelivery() { }

    /// <summary>创建记录。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="window">窗口。</param>
    /// <param name="createdAtUtc">创建时间（UTC）。</param>
    /// <returns>Agent初始上下文投递。</returns>
    public static AgentInitialContextDelivery Create(Guid meetingId, Guid participantId, Guid connectionSessionId,
        AgentContextWindow window, DateTimeOffset createdAtUtc)
    {
        if (meetingId == Guid.Empty || participantId == Guid.Empty || connectionSessionId == Guid.Empty)
            throw new ArgumentException("Meeting, participant and connection are required.");
        ArgumentNullException.ThrowIfNull(window);
        if (window.CandidateFirstSequence is not null and not 1)
            throw new ArgumentException("Initial context must consider all messages through its snapshot.", nameof(window));
        return new()
        {
            MeetingId = meetingId, ParticipantId = participantId, ConnectionSessionId = connectionSessionId,
            SnapshotSequence = window.SnapshotSequence, CandidateFirstSequence = window.CandidateFirstSequence,
            CandidateLastSequence = window.CandidateLastSequence, DeliveredFirstSequence = window.DeliveredFirstSequence,
            DeliveredLastSequence = window.DeliveredLastSequence, DeclaredCharacterLimit = window.DeclaredCharacterLimit,
            DeliveredCharacterCount = window.DeliveredCharacterCount, Truncated = window.Truncated, OverLimit = window.OverLimit,
            TruncatedMessageCount = window.TruncatedMessageCount, ContextFormatVersion = window.ContextFormatVersion,
            State = InitialContextState.Prepared, CreatedAtUtc = createdAtUtc
        };
    }

    /// <summary>确认本次投递。</summary>
    /// <param name="confirmedAtUtc">确认时间（UTC）。</param>
    /// <returns>成功完成确认本次投递时为 true。</returns>
    public bool Confirm(DateTimeOffset confirmedAtUtc)
    {
        if (State == InitialContextState.Confirmed) return false;
        if (confirmedAtUtc < CreatedAtUtc) throw new ArgumentOutOfRangeException(nameof(confirmedAtUtc));
        State = InitialContextState.Confirmed;
        ConfirmedAtUtc = confirmedAtUtc;
        return true;
    }

    /// <summary>获取上下文中实际投递的序号窗口。</summary>
    /// <returns>Agent上下文窗口。</returns>
    public AgentContextWindow GetWindow() => new(SnapshotSequence, CandidateFirstSequence, CandidateLastSequence,
        DeliveredFirstSequence, DeliveredLastSequence, DeclaredCharacterLimit, DeliveredCharacterCount,
        Truncated, OverLimit, TruncatedMessageCount, ContextFormatVersion);
}

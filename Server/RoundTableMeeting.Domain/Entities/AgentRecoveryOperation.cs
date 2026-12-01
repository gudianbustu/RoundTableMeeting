using RoundTableMeeting.Domain.Enums;

namespace RoundTableMeeting.Domain.Entities;

/// <summary>Immutable result receipt. Reading it never allocates a new binding or retry cycle. Agent恢复操作。</summary>
public sealed class AgentRecoveryOperation : BaseEntity
{
    /// <summary>会议标识。</summary>
    public Guid MeetingId { get; private set; }
    /// <summary>参会者标识。</summary>
    public Guid ParticipantId { get; private set; }
    /// <summary>操作类别。</summary>
    public AgentRecoveryOperationKind OperationKind { get; private set; }
    /// <summary>用于识别重复操作的标识。</summary>
    public Guid OperationId { get; private set; }
    /// <summary>请求指纹。</summary>
    public string RequestFingerprint { get; private set; } = string.Empty;
    /// <summary>规范化的显示名。</summary>
    public string? NormalizedDisplayName { get; private set; }
    /// <summary>连接会话标识。</summary>
    public Guid? ConnectionSessionId { get; private set; }
    /// <summary>任务标识。</summary>
    public Guid? TaskId { get; private set; }
    /// <summary>结果连接标识。</summary>
    public Guid? ResultConnectionId { get; private set; }
    /// <summary>结果用于区分新旧连接的代次。</summary>
    public long? ResultConnectionGeneration { get; private set; }
    /// <summary>结果用于识别失效绑定的版本号。</summary>
    public long? ResultBindingVersion { get; private set; }
    /// <summary>目标传输会话的绑定值。</summary>
    public string? TargetTransportBinding { get; private set; }
    /// <summary>结果重试周期。</summary>
    public int? ResultRetryCycle { get; private set; }
    /// <summary>创建时间（UTC）。</summary>
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private AgentRecoveryOperation() { }

    /// <summary>为加入操作创建持久化回执。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="normalizedDisplayName">规范化的显示名。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="fingerprint">指纹。</param>
    /// <param name="resultConnectionId">结果连接标识。</param>
    /// <param name="generation">代次。</param>
    /// <param name="bindingVersion">用于识别失效绑定的版本号。</param>
    /// <param name="targetTransportBinding">目标传输会话的绑定值。</param>
    /// <param name="createdAtUtc">创建时间（UTC）。</param>
    /// <returns>Agent恢复操作。</returns>
    public static AgentRecoveryOperation ForJoin(Guid meetingId, Guid participantId, string normalizedDisplayName,
        Guid operationId, string fingerprint, Guid resultConnectionId, long generation, long bindingVersion,
        string targetTransportBinding, DateTimeOffset createdAtUtc)
    {
        if (string.IsNullOrWhiteSpace(normalizedDisplayName) || normalizedDisplayName.Length > 128)
            throw new ArgumentException("A normalized display name is required.", nameof(normalizedDisplayName));
        var receipt = Create(meetingId, participantId, operationId, fingerprint, createdAtUtc);
        receipt.OperationKind = AgentRecoveryOperationKind.Join;
        receipt.NormalizedDisplayName = normalizedDisplayName;
        receipt.SetConnectionResult(resultConnectionId, generation, bindingVersion, targetTransportBinding);
        return receipt;
    }

    /// <summary>用于恢复。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="connectionSessionId">连接会话标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="fingerprint">指纹。</param>
    /// <param name="generation">代次。</param>
    /// <param name="bindingVersion">用于识别失效绑定的版本号。</param>
    /// <param name="targetTransportBinding">目标传输会话的绑定值。</param>
    /// <param name="createdAtUtc">创建时间（UTC）。</param>
    /// <returns>Agent恢复操作。</returns>
    public static AgentRecoveryOperation ForResume(Guid meetingId, Guid participantId, Guid connectionSessionId,
        Guid operationId, string fingerprint, long generation, long bindingVersion, string targetTransportBinding,
        DateTimeOffset createdAtUtc)
    {
        var receipt = Create(meetingId, participantId, operationId, fingerprint, createdAtUtc);
        receipt.OperationKind = AgentRecoveryOperationKind.Resume;
        receipt.ConnectionSessionId = connectionSessionId;
        receipt.SetConnectionResult(connectionSessionId, generation, bindingVersion, targetTransportBinding);
        return receipt;
    }

    /// <summary>用于重试。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="taskId">任务标识。</param>
    /// <param name="operationId">用于识别重复操作的标识。</param>
    /// <param name="fingerprint">指纹。</param>
    /// <param name="resultRetryCycle">结果重试周期。</param>
    /// <param name="createdAtUtc">创建时间（UTC）。</param>
    /// <returns>Agent恢复操作。</returns>
    public static AgentRecoveryOperation ForRetry(Guid meetingId, Guid participantId, Guid taskId, Guid operationId,
        string fingerprint, int resultRetryCycle, DateTimeOffset createdAtUtc)
    {
        if (taskId == Guid.Empty) throw new ArgumentException("Task is required.", nameof(taskId));
        ArgumentOutOfRangeException.ThrowIfLessThan(resultRetryCycle, 1);
        var receipt = Create(meetingId, participantId, operationId, fingerprint, createdAtUtc);
        receipt.OperationKind = AgentRecoveryOperationKind.Retry;
        receipt.TaskId = taskId;
        receipt.ResultRetryCycle = resultRetryCycle;
        return receipt;
    }

    private static AgentRecoveryOperation Create(Guid meetingId, Guid participantId, Guid operationId,
        string fingerprint, DateTimeOffset createdAtUtc)
    {
        if (meetingId == Guid.Empty || participantId == Guid.Empty || operationId == Guid.Empty)
            throw new ArgumentException("Meeting, participant and operation are required.");
        if (fingerprint is not { Length: 64 } || fingerprint.Any(character => !Uri.IsHexDigit(character)))
            throw new ArgumentException("Request fingerprint must be a SHA-256 digest.", nameof(fingerprint));
        return new()
        {
            MeetingId = meetingId, ParticipantId = participantId, OperationId = operationId,
            RequestFingerprint = fingerprint.ToUpperInvariant(), CreatedAtUtc = createdAtUtc
        };
    }

    private void SetConnectionResult(Guid connectionId, long generation, long bindingVersion, string targetTransportBinding)
    {
        if (connectionId == Guid.Empty) throw new ArgumentException("Connection is required.", nameof(connectionId));
        if (generation is < 1 or > 9007199254740991) throw new ArgumentOutOfRangeException(nameof(generation));
        if (bindingVersion is < 1 or > 9007199254740991) throw new ArgumentOutOfRangeException(nameof(bindingVersion));
        if (string.IsNullOrWhiteSpace(targetTransportBinding) || targetTransportBinding.Length > 128)
            throw new ArgumentException("Target transport binding is required.", nameof(targetTransportBinding));
        ResultConnectionId = connectionId;
        ResultConnectionGeneration = generation;
        ResultBindingVersion = bindingVersion;
        TargetTransportBinding = targetTransportBinding;
    }
}

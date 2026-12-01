namespace RoundTableMeeting.Domain.AgentCollaboration;

/// <summary>The complete durable ownership expected by one transport operation. 连接状态写入所需的代次和绑定条件。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="ConnectionSessionId">连接会话标识。</param>
/// <param name="ConnectionGeneration">用于区分新旧连接的代次。</param>
/// <param name="BindingVersion">用于识别失效绑定的版本号。</param>
/// <param name="TransportBinding">传输会话的绑定值。</param>
public sealed record AgentConnectionFence(Guid MeetingId, Guid ParticipantId, Guid ConnectionSessionId,
    long ConnectionGeneration, long BindingVersion, string TransportBinding);

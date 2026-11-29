using System;

namespace RoundTableMeeting.Abstraction.Services;

/// <summary>Agent连接登记信息。</summary>
/// <param name="MeetingId">会议标识。</param>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="ConnectionSessionId">连接会话标识。</param>
/// <param name="TransportBinding">传输会话的绑定值。</param>
public sealed record AgentConnectionRegistration(Guid MeetingId, Guid ParticipantId, Guid ConnectionSessionId, string TransportBinding)
{
    /// <summary>用于区分新旧连接的代次。</summary>
    public long ConnectionGeneration { get; init; }
    /// <summary>用于识别失效绑定的版本号。</summary>
    public long BindingVersion { get; init; }
}

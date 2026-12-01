using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP连接。</summary>
/// <param name="ConnectionSessionId">连接会话标识。</param>
/// <param name="MeetingId">会议标识。</param>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="DisplayName">显示名。</param>
/// <param name="ConnectionGeneration">用于区分新旧连接的代次。</param>
/// <param name="LeaseExpiresAt">租约到期时间。</param>
/// <param name="LifecycleProof">生命周期凭据。</param>
public sealed record McpConnection(Guid ConnectionSessionId, Guid MeetingId, Guid ParticipantId, string DisplayName,
    long ConnectionGeneration, DateTimeOffset? LeaseExpiresAt, string? LifecycleProof);

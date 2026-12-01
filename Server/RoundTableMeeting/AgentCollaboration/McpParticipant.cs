using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP参会者。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="DisplayName">显示名。</param>
/// <param name="Type">类型。</param>
/// <param name="MembershipState">成员关系状态。</param>
/// <param name="ConnectionState">连接状态。</param>
/// <param name="IsCreator">是否为创建者。</param>
public sealed record McpParticipant(Guid ParticipantId, string DisplayName, string Type, string MembershipState, string ConnectionState, bool IsCreator = false);

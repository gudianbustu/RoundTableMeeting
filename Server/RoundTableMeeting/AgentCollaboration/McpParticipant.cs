using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

public sealed record McpParticipant(Guid ParticipantId, string DisplayName, string Type, string MembershipState, string ConnectionState, bool IsCreator = false);

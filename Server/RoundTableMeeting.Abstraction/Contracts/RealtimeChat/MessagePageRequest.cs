namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MessagePageRequest(long? BeforeSequence = null, long? AfterSequence = null, long? ThroughSequence = null, int? Limit = null, string Scope = "all", Guid? PeerParticipantId = null);

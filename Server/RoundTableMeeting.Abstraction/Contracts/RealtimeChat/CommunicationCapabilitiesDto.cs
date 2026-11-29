namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record CommunicationCapabilitiesDto(string ProtocolVersion, long MaxFileBytes, string SizeUnit, bool PrivateMessages);

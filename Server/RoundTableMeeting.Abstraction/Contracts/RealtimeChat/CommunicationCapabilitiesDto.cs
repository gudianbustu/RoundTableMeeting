namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述通信支持的通信能力的数据。</summary>
/// <param name="ProtocolVersion">协议版本。</param>
/// <param name="MaxFileBytes">单个文件允许的最大字节数。</param>
/// <param name="SizeUnit">大小采用的计量单位。</param>
/// <param name="PrivateMessages">私聊消息。</param>
public sealed record CommunicationCapabilitiesDto(string ProtocolVersion, long MaxFileBytes, string SizeUnit, bool PrivateMessages);

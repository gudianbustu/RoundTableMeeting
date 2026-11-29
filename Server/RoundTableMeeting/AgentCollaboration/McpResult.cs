using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

public sealed record McpResult<T>(bool Succeeded, T? Data, string? ErrorCode = null)
{
    public string ProtocolVersion => "participant-sequence-v2";
    public static McpResult<T> Ok(T value) => new(true, value);
    public static McpResult<T> Fail(string error) => new(false, default, error);
}

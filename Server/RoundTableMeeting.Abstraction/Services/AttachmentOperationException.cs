using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

public sealed class AttachmentOperationException(string code, int status, long? limitBytes = null) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
    public long? LimitBytes { get; } = limitBytes;
}

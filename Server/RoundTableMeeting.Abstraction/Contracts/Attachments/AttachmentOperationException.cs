using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>附件操作异常。</summary>
/// <param name="code">代码。</param>
/// <param name="status">状态。</param>
/// <param name="limitBytes">单次读取的最大字节数。</param>
public sealed class AttachmentOperationException(string code, int status, long? limitBytes = null) : Exception(code)
{
    /// <summary>代码。</summary>
    public string Code { get; } = code;
    /// <summary>状态。</summary>
    public int Status { get; } = status;
    /// <summary>单次读取的最大字节数。</summary>
    public long? LimitBytes { get; } = limitBytes;
}

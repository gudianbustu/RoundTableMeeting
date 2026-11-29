using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP结果。</summary>
/// <typeparam name="T">操作返回的数据类型。</typeparam>
/// <param name="Succeeded">操作是否成功。</param>
/// <param name="Data">业务数据。</param>
/// <param name="ErrorCode">错误代码。</param>
public sealed record McpResult<T>(bool Succeeded, T? Data, string? ErrorCode = null)
{
    /// <summary>协议版本。</summary>
    public string ProtocolVersion => "participant-sequence-v2";
    /// <summary>封装成功的 MCP 工具响应。</summary>
    /// <param name="value">待处理的输入值。</param>
    /// <returns>操作状态及成功时的业务回调的返回值。</returns>
    public static McpResult<T> Ok(T value) => new(true, value);
    /// <summary>记录本次失败并更新后续处理状态。</summary>
    /// <param name="error">错误。</param>
    /// <returns>操作状态及成功时的业务回调的返回值。</returns>
    public static McpResult<T> Fail(string error) => new(false, default, error);
}

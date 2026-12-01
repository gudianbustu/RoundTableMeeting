using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP传输票据。</summary>
/// <param name="Url">地址。</param>
/// <param name="Method">方法。</param>
/// <param name="BearerToken">验证本次传输的持有者令牌。</param>
/// <param name="ExpiresAt">到期时间。</param>
/// <param name="MaxFileBytes">单个文件允许的最大字节数。</param>
public sealed record McpTransferTicket(string Url, string Method, string BearerToken, DateTimeOffset ExpiresAt, long MaxFileBytes);

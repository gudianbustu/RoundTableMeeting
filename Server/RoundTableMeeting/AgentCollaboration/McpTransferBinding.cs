using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP传输绑定。</summary>
/// <param name="Transport">传输会话。</param>
/// <param name="ConnectionId">连接标识。</param>
/// <param name="Method">方法。</param>
/// <param name="AttachmentId">附件标识。</param>
/// <param name="ExpiresAt">到期时间。</param>
public sealed record McpTransferBinding(McpTransportSessionKey Transport, Guid ConnectionId, string Method, Guid? AttachmentId, DateTimeOffset ExpiresAt);

using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP传输票据集合。</summary>
/// <param name="time">提供当前时间的时钟。</param>
/// <param name="options">附件配置项配置。</param>
public sealed class McpTransferTickets(TimeProvider time, IOptions<AttachmentOptions> options)
{
    private readonly Dictionary<string, McpTransferBinding> tickets = [];
    private readonly object sync = new();
    /// <summary>签发限定会议、传输方向和有效期的文件传输票据。</summary>
    /// <param name="transport">传输会话。</param>
    /// <param name="connectionId">连接标识。</param>
    /// <param name="method">方法。</param>
    /// <param name="attachmentId">附件标识。</param>
    /// <returns>MCP传输票据。</returns>
    public McpTransferTicket Issue(McpTransportSessionKey transport, Guid connectionId, string method, Guid? attachmentId)
    {
        lock (sync)
        {
            foreach (var old in tickets.Where(p => p.Value.ExpiresAt <= time.GetUtcNow()).Select(p => p.Key).ToArray()) tickets.Remove(old);
            if (tickets.Count >= 4096 || tickets.Values.Count(t => t.ConnectionId == connectionId) >= 16) throw new McpOperationException("transfer_ticket_limit");
            var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var expires = time.GetUtcNow().AddMinutes(5);
            tickets.Add(secret, new(transport, connectionId, method, attachmentId, expires));
            return new("/mcp-files", method, secret, expires, options.Value.MaxFileBytes);
        }
    }
    /// <summary>查找匹配的记录。</summary>
    /// <param name="token">取消当前操作的令牌。</param>
    /// <returns>MCP传输绑定；没有匹配结果时为 null。</returns>
    public McpTransferBinding? Find(string token)
    {
        lock (sync) return tickets.TryGetValue(token, out var ticket) && ticket.ExpiresAt > time.GetUtcNow() ? ticket : null;
    }
}

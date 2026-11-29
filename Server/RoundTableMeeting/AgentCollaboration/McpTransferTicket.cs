using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
namespace RoundTableMeeting.AgentCollaboration;

public sealed record McpTransferTicket(string Url, string Method, string BearerToken, DateTimeOffset ExpiresAt, long MaxFileBytes);

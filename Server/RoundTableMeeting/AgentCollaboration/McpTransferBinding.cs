using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
namespace RoundTableMeeting.AgentCollaboration;

public sealed record McpTransferBinding(McpTransportSessionKey Transport, Guid ConnectionId, string Method, Guid? AttachmentId, DateTimeOffset ExpiresAt);

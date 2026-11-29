using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>消息文本分页。</summary>
/// <param name="Text">文本。</param>
/// <param name="NextByteOffset">下一次字节偏移量。</param>
/// <param name="TotalBytes">完整内容的字节数。</param>
public sealed record MessageTextPage(string Text, long? NextByteOffset, long TotalBytes);

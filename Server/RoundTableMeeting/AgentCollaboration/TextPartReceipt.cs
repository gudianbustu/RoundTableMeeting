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

/// <summary>文本分片回执。</summary>
/// <param name="DraftId">草稿标识。</param>
/// <param name="Index">索引。</param>
/// <param name="PartCount">分片数量。</param>
public sealed record TextPartReceipt(Guid DraftId, int Index, int PartCount);

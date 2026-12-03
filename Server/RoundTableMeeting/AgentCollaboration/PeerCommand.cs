using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Abstraction.Contracts.Meetings;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>对端要处理的命令。</summary>
/// <param name="Room">房间。</param>
/// <param name="DisplayName">显示名。</param>
/// <param name="MessageId">消息标识。</param>
/// <param name="Content">正文。</param>
/// <param name="AttachmentIds">随消息提交的附件标识列表。</param>
/// <param name="ReplyToMessageId">被回复的消息标识。</param>
/// <param name="AttachmentId">附件标识。</param>
/// <param name="BeforeSequence">上界序号（不含）。</param>
/// <param name="Limit">最大返回条数。</param>
/// <param name="ClientSubmissionId">客户端为本次提交分配的幂等标识。</param>
/// <param name="RecipientParticipantId">接收者参会者标识。</param>
/// <param name="RecipientDisplayName">接收者显示名。</param>
/// <param name="DraftId">草稿标识。</param>
/// <param name="PartIndex">分片索引。</param>
/// <param name="PartCount">分片数量。</param>
/// <param name="TotalBytes">完整内容的字节数。</param>
/// <param name="Destination">目的地。</param>
/// <param name="OffsetBytes">从内容起始处计算的字节偏移量。</param>
/// <param name="LimitBytes">单次读取的最大字节数。</param>
/// <param name="SignedInvitation">目标站点签发的邀请。</param>
/// <param name="AdmissionSession">入口宿主为该会话邀请派生的重试标识。</param>
/// <param name="ActivityNote">可选的当前活动短描述。</param>
/// <param name="ListenMode">监听模式（如 wakeup）。</param>
public sealed record PeerCommand(string? Room = null, string? DisplayName = null,
    Guid MessageId = default, string? Content = null, Guid[]? AttachmentIds = null,
    Guid? ReplyToMessageId = null, Guid? AttachmentId = null, long? BeforeSequence = null, int Limit = 5,
    Guid ClientSubmissionId = default, Guid? RecipientParticipantId = null, string? RecipientDisplayName = null,
    Guid DraftId = default, int PartIndex = 0, int PartCount = 0, long TotalBytes = 0, string? Destination = null,
    long OffsetBytes = 0, int LimitBytes = 16384, string? SignedInvitation = null, Guid? AdmissionSession = null,
    string? ActivityNote = null, string? ListenMode = null);

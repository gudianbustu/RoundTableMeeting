using System.Globalization;
using System.Text;
using RoundTableMeeting.RoomChat.Domain.Entities;
namespace RoundTableMeeting.RoomChat.Application.RealtimeChat;

/// <summary>已解析的提及。</summary>
/// <param name="ParticipantId">参会者标识。</param>
/// <param name="DisplayName">显示名。</param>
/// <param name="StartOffset">起始偏移量。</param>
/// <param name="Length">长度。</param>
/// <param name="IsGroup">是否为分组。</param>
public sealed record ParsedMention(Guid ParticipantId, string DisplayName, int StartOffset, int Length, bool IsGroup = false);

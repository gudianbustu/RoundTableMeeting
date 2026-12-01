using System.Globalization;
using System.Text;
using RoundTableMeeting.Domain.Entities;
namespace RoundTableMeeting.Application.RealtimeChat;

/// <summary>提及参会者。</summary>
/// <param name="Id">标识。</param>
/// <param name="DisplayName">显示名。</param>
/// <param name="NormalizedDisplayName">规范化的显示名。</param>
public sealed record MentionParticipant(Guid Id, string DisplayName, string NormalizedDisplayName);

using System.Globalization;
using System.Text;
using RoundTableMeeting.RoomChat.Domain.Entities;
namespace RoundTableMeeting.RoomChat.Application.RealtimeChat;

/// <summary>在消息正文中解析参会者提及，并返回对应的身份和文本位置。</summary>
public interface IMessageMentionParser
{
    /// <summary>从正文中识别指向参会者的提及及其位置。</summary>
    /// <param name="content">消息正文。</param>
    /// <param name="participants">参会者列表。</param>
    /// <param name="candidates">候选项。</param>
    /// <returns>已解析的提及列表，包含目标身份和正文位置。</returns>
    IReadOnlyList<ParsedMention> Parse(string content, IReadOnlyList<MentionParticipant> participants, IReadOnlyList<RoundTableMeeting.RoomChat.Abstraction.Contracts.RealtimeChat.MentionCandidateDto>? candidates = null);
}

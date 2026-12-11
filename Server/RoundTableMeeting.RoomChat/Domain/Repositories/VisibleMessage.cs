using RoundTableMeeting.RoomChat.Domain.Entities;
namespace RoundTableMeeting.RoomChat.Domain.Repositories;

/// <summary>可见消息。</summary>
/// <param name="Message">消息。</param>
/// <param name="Sequence">序号。</param>
/// <param name="CurrentAuthorName">当前发送者名称。</param>
public sealed record VisibleMessage(MeetingMessage Message, long Sequence, string? CurrentAuthorName = null);

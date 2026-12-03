using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>定向私聊已保存。</summary>
/// <param name="Message">服务端已按照当前身份映射的消息。</param>
public sealed record PrivateMessagePosted(MessageDto Message) : MeetingEvent(Message.MeetingId);

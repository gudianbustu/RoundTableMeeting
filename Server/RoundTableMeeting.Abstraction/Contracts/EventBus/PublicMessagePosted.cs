using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>公屏发言已保存。</summary>
/// <param name="Message">服务端已按照当前身份映射的消息。</param>
public sealed record PublicMessagePosted(MessageDto Message) : MeetingEvent(Message.MeetingId);

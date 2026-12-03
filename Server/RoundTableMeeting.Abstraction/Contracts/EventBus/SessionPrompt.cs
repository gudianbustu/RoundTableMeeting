using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>服务端指引和获准读取的消息正文分别传递。</summary>
/// <param name="Purpose">会话处理要求。</param>
/// <param name="Guide">由服务端生成的操作指引。</param>
/// <param name="Message">服务端已按照当前身份映射的消息。</param>
public sealed record SessionPrompt(string Purpose, string Guide, MessageDto Message);

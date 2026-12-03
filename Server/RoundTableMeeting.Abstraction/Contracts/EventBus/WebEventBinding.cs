namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>经本场订阅鉴权后建立的页面绑定，重连替换连接代次。</summary>
/// <param name="MeetingId">会议。</param>
/// <param name="ReceiverId">取自认证的参会身份。</param>
/// <param name="SubscriptionId">单个页面的订阅标识。</param>
/// <param name="ConnectionId">当前 SignalR 连接代次。</param>
public sealed record WebEventBinding(Guid MeetingId, Guid ReceiverId, Guid SubscriptionId, string ConnectionId);

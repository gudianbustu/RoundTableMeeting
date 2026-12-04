namespace RoundTableMeeting.AgentCollaboration;

/// <summary>向已绑定的插件返回待执行的参会操作及其确认标识。</summary>
/// <param name="Action">切换模式或请求退会。</param>
/// <param name="RequestId">对应用户操作的标识。</param>
/// <param name="Mode">服务端确认的当前模式。</param>
public sealed record AgentControlReply(string? Action, Guid? RequestId, string? Mode);

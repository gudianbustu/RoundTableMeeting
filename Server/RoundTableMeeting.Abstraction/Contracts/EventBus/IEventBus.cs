namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>从已提交的会议事实与授权目标派生指定类型的出站结果。</summary>
public interface IEventBus
{
    /// <summary>管理登录网页独立领取的账号级通知。</summary>
    IAccountEventSubscriptions Accounts { get; }

    /// <summary>登记网页绑定、领取已派生的输出并确认应用位置。</summary>
    IWebEventSubscriptions Web { get; }

    /// <summary>按会话绑定领取持久化的指引，并确认已经处理的事件。</summary>
    ISessionEventSubscriptions Sessions { get; }

    /// <summary>在调用者的业务事务中登记事实对应的出站投递。</summary>
    /// <typeparam name="TFact">业务事实类型。</typeparam>
    /// <param name="fact">与当前事务及授权上下文对应的事实。</param>
    void Publish<TFact>(TFact fact) where TFact : MeetingEvent;

    /// <summary>调用与事实类型和出站类型匹配的处理器。</summary>
    /// <typeparam name="TEvent">已提交的事实类型。</typeparam>
    /// <typeparam name="TOutput">目标订阅需要的完整出站结果。</typeparam>
    /// <param name="fact">业务事实。</param>
    /// <param name="participantId">目标参会身份。</param>
    /// <returns>按目标授权生成的投递。</returns>
    TOutput Project<TEvent, TOutput>(TEvent fact, Guid participantId) where TEvent : MeetingEvent;
}

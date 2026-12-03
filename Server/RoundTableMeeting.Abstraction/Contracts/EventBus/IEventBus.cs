namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>从已提交的会议事实与授权目标派生指定类型的出站结果。</summary>
public interface IEventBus
{
    /// <summary>调用与事实类型和出站类型匹配的处理器。</summary>
    /// <typeparam name="TEvent">已提交的事实类型。</typeparam>
    /// <typeparam name="TOutput">目标订阅需要的完整出站结果。</typeparam>
    /// <param name="fact">业务事实。</param>
    /// <param name="participantId">目标参会身份。</param>
    /// <returns>按目标授权生成的投递。</returns>
    TOutput Project<TEvent, TOutput>(TEvent fact, Guid participantId) where TEvent : MeetingEvent;
}

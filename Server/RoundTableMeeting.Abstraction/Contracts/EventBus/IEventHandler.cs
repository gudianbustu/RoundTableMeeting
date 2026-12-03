namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>将某类会议事实处理成一个目标可使用的出站结果。</summary>
/// <typeparam name="TEvent">已提交的事实类型。</typeparam>
/// <typeparam name="TOutput">输出结果类型。</typeparam>
public interface IEventHandler<in TEvent, out TOutput> where TEvent : MeetingEvent
{
    /// <summary>复核目标权限并生成出站结果。</summary>
    /// <param name="fact">业务事实。</param>
    /// <param name="participantId">目标参会身份。</param>
    /// <returns>与当前身份对应的投递。</returns>
    TOutput Handle(TEvent fact, Guid participantId);
}

namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>在业务事务提交之前为事实登记所有授权输出。</summary>
/// <typeparam name="TFact">由该发布处理器接受的事实。</typeparam>
public interface IEventPublisher<in TFact> where TFact : MeetingEvent
{
    /// <summary>与业务写入共用工作单元，由调用者统一提交。</summary>
    /// <param name="fact">在当前事务中已完成业务校验的事实。</param>
    void Publish(TFact fact);
}

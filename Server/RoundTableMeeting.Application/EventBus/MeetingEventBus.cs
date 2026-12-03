using Materal.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Contracts.EventBus;

namespace RoundTableMeeting.Application.EventBus;

/// <summary>通过当前作用域中注册的处理器派生端侧投递。</summary>
/// <param name="services">投递所在作用域。</param>
public sealed class MeetingEventBus(IServiceProvider services) : IEventBus, IScopedDependency<IEventBus>
{
    /// <inheritdoc/>
    public TOutput Project<TEvent, TOutput>(TEvent fact, Guid participantId) where TEvent : MeetingEvent
        => services.GetRequiredService<IEventHandler<TEvent, TOutput>>().Handle(fact, participantId);
}

using Counter.Abstraction;
namespace Counter.Application;

public sealed class CounterActions(ICounterStore store)
{
    public long Increment(Guid id, Guid room, Guid generation, Guid actor, Guid recipient, IReadOnlyDictionary<Guid,long> agents)
    {
        if (id == Guid.Empty || !agents.TryGetValue(recipient, out var epoch))
            throw new ArgumentException("请选择当前房间内的 AI。");
        return store.Increment(id, room, generation, actor, recipient, epoch);
    }
}

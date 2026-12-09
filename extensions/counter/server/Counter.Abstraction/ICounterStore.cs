using Counter.Domain;
namespace Counter.Abstraction;

public interface ICounterStore
{
    long Read(Guid room);
    long Increment(Guid id, Guid room, Guid generation, Guid actor, Guid recipient, long epoch);
    IReadOnlyList<Increment> Pending();
    void Confirm(Guid id);
    void Delete(Guid room);
}

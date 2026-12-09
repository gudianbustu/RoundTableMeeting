namespace Counter.Domain;

public sealed record Increment(Guid Id, Guid Room, Guid Generation, Guid Actor, Guid Recipient, long Epoch, long Value);

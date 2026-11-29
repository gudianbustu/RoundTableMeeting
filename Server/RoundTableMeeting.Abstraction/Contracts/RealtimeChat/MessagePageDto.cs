namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public sealed record MessagePageDto(IReadOnlyList<MessageDto> Items, bool HasMoreBefore, bool HasMoreAfter, long? FirstSequence, long? LastSequence, long? NextBeforeSequence, long? NextAfterSequence)
{
    public long VisibleThroughSequence { get; init; }
}

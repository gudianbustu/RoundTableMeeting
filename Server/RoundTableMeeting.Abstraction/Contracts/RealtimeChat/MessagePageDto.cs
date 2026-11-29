namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

/// <summary>描述消息分页的数据。</summary>
/// <param name="Items">条目列表。</param>
/// <param name="HasMoreBefore">当前结果之前是否还有消息。</param>
/// <param name="HasMoreAfter">当前结果之后是否还有消息。</param>
/// <param name="FirstSequence">首个序号。</param>
/// <param name="LastSequence">最后一个序号。</param>
/// <param name="NextBeforeSequence">向更早消息翻页使用的上界序号。</param>
/// <param name="NextAfterSequence">向后续消息翻页使用的起始序号。</param>
public sealed record MessagePageDto(IReadOnlyList<MessageDto> Items, bool HasMoreBefore, bool HasMoreAfter, long? FirstSequence, long? LastSequence, long? NextBeforeSequence, long? NextAfterSequence)
{
    /// <summary>成员可见的最后序号。</summary>
    public long VisibleThroughSequence { get; init; }
}

namespace RoundTableMeeting.RoomChat.Domain.Repositories;

/// <summary>会议消息序号范围及数量。</summary>
/// <param name="HighWatermarkSequence">已分配的最大可见序号序号。</param>
/// <param name="FirstSequence">首个序号。</param>
/// <param name="MessageCount">消息数量。</param>
public sealed record MessageSequenceSummary(long HighWatermarkSequence, long? FirstSequence, int MessageCount);

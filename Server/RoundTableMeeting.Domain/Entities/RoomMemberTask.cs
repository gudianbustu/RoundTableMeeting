namespace RoundTableMeeting.Domain.Entities;

/// <summary>扩展为房间成员登记的业务待办。</summary>
public sealed class RoomMemberTask
{
    /// <summary>房间。</summary>
    public Guid MeetingId { get; init; }
    /// <summary>登记任务的扩展。</summary>
    public required string ExtensionId { get; init; }
    /// <summary>成员。</summary>
    public Guid ParticipantId { get; init; }
    /// <summary>扩展分配的稳定编号。</summary>
    public Guid TaskId { get; init; }
    /// <summary>扩展已完成该任务。</summary>
    public bool Completed { get; set; }
}

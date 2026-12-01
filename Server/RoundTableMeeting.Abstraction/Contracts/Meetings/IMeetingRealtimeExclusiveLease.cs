using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.Abstraction.Services;

/// <summary>表示独占会议的租约；关闭操作可在释放前确认会议已关闭。</summary>
public interface IMeetingRealtimeExclusiveLease : IDisposable {
    /// <summary>将独占租约对应的会议标记为已关闭。</summary>
    void CommitClosed(); }

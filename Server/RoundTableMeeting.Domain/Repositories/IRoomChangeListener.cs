namespace RoundTableMeeting.Domain.Repositories;

/// <summary>在房间事务成功提交后交接场景通知。</summary>
public interface IRoomChangeListener
{
    /// <summary>交接已提交的变更，失败由后台恢复。</summary>
    /// <param name="room">发生变化的房间。</param>
    Task CommittedAsync(Guid room);
}

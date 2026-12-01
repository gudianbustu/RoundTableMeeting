namespace RoundTableMeeting.Abstraction.Persistence;

/// <summary>
/// 定义数据库可用性探测能力
/// </summary>
public interface IDatabaseAvailabilityChecker
{
    /// <summary>
    /// 探测数据库当前是否可访问
    /// </summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>数据库可访问时为 true。</returns>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);
}

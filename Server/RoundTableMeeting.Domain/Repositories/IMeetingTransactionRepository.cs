namespace RoundTableMeeting.Domain.Repositories;

/// <summary>在同一事务内执行会议操作，统一保存并提交变更。</summary>
public interface IMeetingTransactionRepository
{
    /// <summary>在事务内执行回调并返回其结果。</summary>
    /// <typeparam name="T">操作返回的数据类型。</typeparam>
    /// <param name="action">在同一事务中执行的业务回调。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>事务成功提交后，业务回调返回的值。</returns>
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default);
}

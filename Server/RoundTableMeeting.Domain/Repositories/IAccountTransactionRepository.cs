namespace RoundTableMeeting.Domain.Repositories;

/// <summary>在同一数据库事务中执行业务回调并提交账号变更。</summary>
public interface IAccountTransactionRepository
{
    /// <summary>在事务内执行回调并返回其结果。</summary>
    /// <typeparam name="T">操作返回的数据类型。</typeparam>
    /// <param name="action">在同一事务中执行的业务回调。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>事务成功提交后，业务回调返回的值。</returns>
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default);
}

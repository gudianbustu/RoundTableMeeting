using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.UnitOfWork;

/// <summary>
/// 汇总实体变更并通过一次提交持久化
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// 登记实体新增
    /// </summary>
    /// <param name="entity">要登记的实体。</param>
    void RegisterAdd(BaseEntity entity);

    /// <summary>
    /// 登记实体修改
    /// </summary>
    /// <param name="entity">要登记的实体。</param>
    void RegisterEdit(BaseEntity entity);

    /// <summary>
    /// 登记实体删除
    /// </summary>
    /// <param name="entity">要登记的实体。</param>
    void RegisterDelete(BaseEntity entity);

    /// <summary>
    /// 提交当前工作单元中的所有变更
    /// </summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>持久化到数据库的状态项数量。</returns>
    Task<int> CommitAsync(CancellationToken cancellationToken = default);
}

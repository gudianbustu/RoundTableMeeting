using RoundTableMeeting.Domain.Entities;
using Materal.TTA.Common;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>
/// 定义用户账号的持久化查询
/// </summary>
public interface IUserAccountRepository : IRepository<UserAccount, Guid>
{
    /// <summary>统计具有管理员权限的账号数量。</summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>具有管理员权限的账号数量。</returns>
    Task<int> CountAdministratorsAsync(CancellationToken cancellationToken = default);
    /// <summary>修改指定用户的昵称。</summary>
    /// <param name="id">账号的唯一标识。</param>
    /// <param name="nickname">昵称。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    Task UpdateNicknameAsync(Guid id, string nickname, CancellationToken cancellationToken = default);
    /// <summary>更新指定账号的密码哈希。</summary>
    /// <param name="id">账号的唯一标识。</param>
    /// <param name="passwordHash">密码哈希。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    Task UpdatePasswordHashAsync(Guid id, string passwordHash, CancellationToken cancellationToken = default);
    /// <summary>更新指定账号的管理员标记。</summary>
    /// <param name="id">账号的唯一标识。</param>
    /// <param name="isAdmin">是否授予管理员权限。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    Task UpdateAdministratorAsync(Guid id, bool isAdmin, CancellationToken cancellationToken = default);
    /// <summary>
    /// 按规范化用户名和主键稳定列出全部账号。
    /// </summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>排序后的账号列表。</returns>
    Task<IReadOnlyList<UserAccount>> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 按规范化用户名查找账号
    /// </summary>
    /// <param name="normalizedUsername">规范化的用户名。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>用户账号；没有匹配结果时为 null。</returns>
    Task<UserAccount?> FindByNormalizedUsernameAsync(string normalizedUsername, CancellationToken cancellationToken = default);

    /// <summary>
    /// 按主键查找账号
    /// </summary>
    /// <param name="id">账号的唯一标识。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>匹配的账号；不存在时为 null。</returns>
    Task<UserAccount?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);
}

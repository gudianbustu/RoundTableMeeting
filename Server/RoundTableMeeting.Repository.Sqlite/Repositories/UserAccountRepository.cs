using Microsoft.EntityFrameworkCore;
using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <summary>
/// 提供用户账号的 SQLite 查询能力
/// </summary>
public sealed class UserAccountRepository : SqliteRepository<UserAccount, Guid>, IUserAccountRepository, IScopedDependency<IUserAccountRepository>
{
    /// <summary>
    /// 用于数据库操作的 EF Core 上下文
    /// </summary>
    private readonly RoundTableMeetingDbContext dbContext;

    /// <summary>
    /// 使用作用域内 EF Core 上下文初始化用户仓储
    /// </summary>
    /// <param name="dbContext">用于读写数据库的 EF Core 上下文。</param>
    public UserAccountRepository(RoundTableMeetingDbContext dbContext)
        : base(dbContext)
    {
        this.dbContext = dbContext;
    }

    /// <summary>
    /// 按规范化用户名查询账号
    /// </summary>
    /// <inheritdoc/>
    public Task<UserAccount?> FindByNormalizedUsernameAsync(string normalizedUsername, CancellationToken cancellationToken = default)
        => dbContext.UserAccounts.AsNoTracking().SingleOrDefaultAsync(account => account.NormalizedUsername == normalizedUsername, cancellationToken);

    /// <summary>
    /// 稳定排序读取全部账号。
    /// </summary>
    /// <inheritdoc/>
    public async Task<IReadOnlyList<UserAccount>> ListAllAsync(CancellationToken cancellationToken = default)
        => await dbContext.UserAccounts
            .AsNoTracking()
            .OrderBy(account => account.NormalizedUsername)
            .ThenBy(account => account.ID)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// 按用户标识查询账号
    /// </summary>
    /// <inheritdoc/>
    public Task<UserAccount?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => dbContext.UserAccounts.AsNoTracking().SingleOrDefaultAsync(account => account.ID == id, cancellationToken);
    /// <inheritdoc/>
    public Task<int> CountAdministratorsAsync(CancellationToken cancellationToken = default)
        => dbContext.UserAccounts.CountAsync(account => account.IsAdmin, cancellationToken);

    /// <inheritdoc/>
    public async Task UpdateNicknameAsync(Guid id, string nickname, CancellationToken cancellationToken = default)
        => await dbContext.UserAccounts.Where(account => account.ID == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(account => account.Nickname, nickname), cancellationToken);

    /// <inheritdoc/>
    public async Task UpdatePasswordHashAsync(Guid id, string passwordHash, CancellationToken cancellationToken = default)
        => await dbContext.UserAccounts.Where(account => account.ID == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(account => account.PasswordHash, passwordHash), cancellationToken);

    /// <inheritdoc/>
    public async Task UpdateAdministratorAsync(Guid id, bool isAdmin, CancellationToken cancellationToken = default)
        => await dbContext.UserAccounts.Where(account => account.ID == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(account => account.IsAdmin, isAdmin), cancellationToken);
}

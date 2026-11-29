using Materal.TTA.Common;
using Materal.TTA.SqliteEFRepository;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <summary>
/// 提供共用的 SQLite 仓储基类
/// </summary>
/// <typeparam name="TEntity">仓储或工作单元处理的实体类型。</typeparam>
/// <typeparam name="TPrimaryKeyType">实体主键的类型。</typeparam>
/// <param name="dbContext">用于读写数据库的 EF Core 上下文。</param>
public abstract class SqliteRepository<TEntity, TPrimaryKeyType>(RoundTableMeetingDbContext dbContext)
    : SqliteEFRepositoryImpl<TEntity, TPrimaryKeyType, RoundTableMeetingDbContext>(dbContext)
    where TEntity : class, IEntity<TPrimaryKeyType>, new()
    where TPrimaryKeyType : struct
{
}

using Microsoft.EntityFrameworkCore;

namespace RoundTableMeeting.Repository.Sqlite.Database;

/// <summary>
/// 表示应用持久化模型的 EF Core 上下文
/// </summary>
/// <param name="options">用于读写数据库的 EF Core 上下文配置项保存会议、成员、消息及相关数据的 EF Core 上下文。</param>
public sealed class RoundTableMeetingDbContext(DbContextOptions<RoundTableMeetingDbContext> options)
    : DbContext(options)
{
    /// <summary>
    /// 用户账号实体集合
    /// </summary>
    public DbSet<RoundTableMeeting.Domain.Entities.UserAccount> UserAccounts => Set<RoundTableMeeting.Domain.Entities.UserAccount>();
    /// <summary>会议列表。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.Meeting> Meetings => Set<RoundTableMeeting.Domain.Entities.Meeting>();
    /// <summary>会议参会者列表。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.MeetingParticipant> MeetingParticipants => Set<RoundTableMeeting.Domain.Entities.MeetingParticipant>();
    /// <summary>会议创建回执列表。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.MeetingCreationReceipt> MeetingCreationReceipts => Set<RoundTableMeeting.Domain.Entities.MeetingCreationReceipt>();
    /// <summary>Agent连接会话集合。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.AgentConnectionSession> AgentConnectionSessions => Set<RoundTableMeeting.Domain.Entities.AgentConnectionSession>();
    /// <summary>Agent上下文游标集合。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.AgentContextCursor> AgentContextCursors => Set<RoundTableMeeting.Domain.Entities.AgentContextCursor>();
    /// <summary>Agent恢复操作记录。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.AgentRecoveryOperation> AgentRecoveryOperations => Set<RoundTableMeeting.Domain.Entities.AgentRecoveryOperation>();

    /// <summary>
    /// 校验账号后同步保存实体变更
    /// </summary>
    /// <inheritdoc/>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateUserAccounts();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>
    /// 校验账号后同步保存实体变更
    /// </summary>
    /// <inheritdoc/>
    public override int SaveChanges() => SaveChanges(true);

    /// <summary>
    /// 校验账号后异步保存实体变更
    /// </summary>
    /// <inheritdoc/>
    internal Func<CancellationToken, Task>? CaptureRoomChanges { get; set; }

    /// <inheritdoc/>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateUserAccounts();
        if (CaptureRoomChanges != null) await CaptureRoomChanges(cancellationToken);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// 校验账号后异步保存实体变更
    /// </summary>
    /// <inheritdoc/>
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => SaveChangesAsync(true, cancellationToken);

    /// <summary>
    /// 校验待持久化账号的完整性
    /// </summary>
    private void ValidateUserAccounts()
    {
        // 在 EF 将已跟踪写入发送到 SQLite 前执行校验
        foreach (var entry in ChangeTracker.Entries<RoundTableMeeting.Domain.Entities.UserAccount>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified))
        {
            var account = entry.Entity;
            if (string.IsNullOrEmpty(account.Username)
                || account.Username.Length > 64
                || string.IsNullOrEmpty(account.NormalizedUsername)
                || account.NormalizedUsername.Length > 128
                || string.IsNullOrEmpty(account.Nickname)
                || account.Nickname.Length > 64
                || string.IsNullOrEmpty(account.PasswordHash))
            {
                throw new InvalidOperationException("User account is not initialized for persistence.");
            }
        }
    }

    /// <summary>
    /// 加载仓储程序集中的实体配置
    /// </summary>
    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RoundTableMeetingDbContext).Assembly);
    }
}

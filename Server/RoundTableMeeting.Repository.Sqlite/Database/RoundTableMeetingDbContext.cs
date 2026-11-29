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
    /// <summary>会议消息列表。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.MeetingMessage> MeetingMessages => Set<RoundTableMeeting.Domain.Entities.MeetingMessage>();
    /// <summary>消息提及记录。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.MessageMention> MessageMentions => Set<RoundTableMeeting.Domain.Entities.MessageMention>();
    /// <summary>消息已追加事件集合。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.MessageAppendedEvent> MessageAppendedEvents => Set<RoundTableMeeting.Domain.Entities.MessageAppendedEvent>();
    /// <summary>消息事件投递记录。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.MessageEventDelivery> MessageEventDeliveries => Set<RoundTableMeeting.Domain.Entities.MessageEventDelivery>();
    /// <summary>Agent连接会话集合。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.AgentConnectionSession> AgentConnectionSessions => Set<RoundTableMeeting.Domain.Entities.AgentConnectionSession>();
    /// <summary>Agent上下文游标集合。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.AgentContextCursor> AgentContextCursors => Set<RoundTableMeeting.Domain.Entities.AgentContextCursor>();
    /// <summary>Agent回复任务集合。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.AgentReplyTask> AgentReplyTasks => Set<RoundTableMeeting.Domain.Entities.AgentReplyTask>();
    /// <summary>Agent协作边界记录。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.AgentCollaborationBoundary> AgentCollaborationBoundaries => Set<RoundTableMeeting.Domain.Entities.AgentCollaborationBoundary>();
    /// <summary>Agent任务投递尝试次数。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.AgentTaskDeliveryAttempt> AgentTaskDeliveryAttempts => Set<RoundTableMeeting.Domain.Entities.AgentTaskDeliveryAttempt>();
    /// <summary>Agent初始上下文投递记录。</summary>
    public DbSet<RoundTableMeeting.Domain.Entities.AgentInitialContextDelivery> AgentInitialContextDeliveries => Set<RoundTableMeeting.Domain.Entities.AgentInitialContextDelivery>();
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
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateUserAccounts();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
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

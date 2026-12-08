using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Application.RealtimeChat;
using RoundTableMeeting.Repository.Sqlite.Repositories;
using RoundTableMeeting.Application.Meetings;
using RoundTableMeeting.Repository.Sqlite.UnitOfWork;

namespace RoundTableMeeting.Repository.Sqlite.Tests;

public sealed class MultiAgentDatabaseBoundaryTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ActualConnectionOpenRequiresForeignKeys(bool asynchronous, bool enabled)
    {
        await using var db = new RoundTableMeetingDbContext(new DbContextOptionsBuilder<RoundTableMeetingDbContext>()
            .UseSqlite($"Data Source=:memory:;Foreign Keys={enabled};Pooling=False")
            .AddInterceptors(new SqliteConnectionInterceptor()).Options);
        if (!enabled)
        {
            if (asynchronous) await Assert.ThrowsAsync<InvalidOperationException>(() => db.Database.OpenConnectionAsync(cancellationToken: TestContext.Current.CancellationToken));
            else Assert.Throws<InvalidOperationException>(() => db.Database.OpenConnection());
            return;
        }
        if (asynchronous) await db.Database.OpenConnectionAsync(cancellationToken: TestContext.Current.CancellationToken);
        else db.Database.OpenConnection();
        Assert.Equal(1, await db.Database.SqlQueryRaw<long>("SELECT foreign_keys AS Value FROM pragma_foreign_keys").SingleAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <inheritdoc/>
public sealed class MeetingParticipantRepository : IMeetingParticipantRepository, IScopedDependency<IMeetingParticipantRepository>, IScopedDependency, IRegisterType, IRegisterType<IMeetingParticipantRepository>
{
	private readonly RoundTableMeetingDbContext dbContext;

	/// <summary>初始化会议中的参会身份及成员状态仓储。</summary>
	/// <param name="dbContext">用于读写数据库的 EF Core 上下文。</param>
	public MeetingParticipantRepository(RoundTableMeetingDbContext dbContext)
	{
		this.dbContext = dbContext;
	}

	/// <inheritdoc/>
	public Task<MeetingParticipant?> FindByUserAsync(Guid meetingId, Guid userId, CancellationToken cancellationToken = default(CancellationToken))
	{
		return dbContext.Set<MeetingParticipant>().SingleOrDefaultAsync((MeetingParticipant x) => x.MeetingId == meetingId && x.UserId == userId, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<MeetingParticipant?> FindByNormalizedNameAsync(Guid meetingId, string normalizedDisplayName, CancellationToken cancellationToken = default(CancellationToken))
	{
		return dbContext.Set<MeetingParticipant>().AsNoTracking().SingleOrDefaultAsync((MeetingParticipant x) => x.MeetingId == meetingId && x.NormalizedDisplayName == normalizedDisplayName, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<bool> IsNameTakenAsync(Guid meetingId, string normalizedDisplayName, CancellationToken cancellationToken = default(CancellationToken))
	{
		return dbContext.Set<MeetingParticipant>().AnyAsync((MeetingParticipant x) => x.MeetingId == meetingId && x.NormalizedDisplayName == normalizedDisplayName, cancellationToken);
	}

    /// <inheritdoc/>
    public Task<MeetingParticipant> GetMemberAsync(Guid meetingId, Guid participantId, CancellationToken ct) =>
        dbContext.MeetingParticipants.AsNoTracking().SingleAsync(p => p.MeetingId == meetingId && p.ID == participantId, ct);

    /// <inheritdoc/>
    public Task SaveHeartbeatAsync(MeetingParticipant member, CancellationToken ct) =>
        dbContext.MeetingParticipants.Where(p => p.MeetingId == member.MeetingId && p.ID == member.ID &&
            p.RemovalEpoch == member.RemovalEpoch)
            .ExecuteUpdateAsync(update => update.SetProperty(p => p.PluginSeenAt, member.PluginSeenAt), ct);

	/// <inheritdoc/>
	public async Task<IReadOnlyList<MeetingParticipant>> ListAsync(Guid meetingId, CancellationToken cancellationToken = default(CancellationToken))
	{
		return (from participant in await (from x in dbContext.Set<MeetingParticipant>().AsNoTracking()
				where x.MeetingId == meetingId
				select x).ToListAsync(cancellationToken)
			orderby participant.JoinedAtUtc, participant.ID
			select participant).ToArray();
	}
}

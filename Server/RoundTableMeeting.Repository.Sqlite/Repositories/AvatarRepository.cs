using Materal.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Database;

namespace RoundTableMeeting.Repository.Sqlite.Repositories;

/// <inheritdoc/>
public sealed class AvatarRepository(RoundTableMeetingDbContext db) : IAvatarRepository, IScopedDependency<IAvatarRepository>
{
    private static AvatarEntry Entry(string id, string name) => new(id, name, $"/api/avatars/{id}/image", "uploaded");

    /// <inheritdoc/>
    public AvatarEntry StageUpload(string name, byte[] png, Guid ownerId)
    {
        var id = Guid.NewGuid().ToString("N");
        var entry = Entry(id, name);
        db.Add(new AvatarAsset { Id = id, Name = name, Png = png, OwnerId = ownerId });
        return entry;
    }

    /// <inheritdoc/>
    public Task<AvatarImage?> ReadImageAsync(string id, Guid viewer, CancellationToken ct) =>
        db.Set<AvatarAsset>().Where(a => a.Id == id && (a.OwnerId == null || a.OwnerId == viewer ||
            db.Set<MeetingParticipant>().Any(owner => owner.UserId == a.OwnerId &&
                db.Set<MeetingParticipant>().Any(reader => reader.MeetingId == owner.MeetingId && reader.UserId == viewer))))
            .Select(a => new AvatarImage(a.Png, a.OwnerId)).SingleOrDefaultAsync(ct);

    /// <inheritdoc/>
    public Task SetAccountAsync(Guid userId, string url, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO AvatarSelections (OwnerId, IsAccount, Url) VALUES ({userId}, 1, {url})
            ON CONFLICT(OwnerId, IsAccount) DO UPDATE SET Url=excluded.Url
            """, ct);

    /// <inheritdoc/>
    public Task<string?> GetAccountAsync(Guid userId, CancellationToken ct) =>
        db.Set<AvatarSelection>().Where(x => x.IsAccount && x.OwnerId == userId).Select(x => x.Url).SingleOrDefaultAsync(ct);

    private IQueryable<AvatarColorAssignment> Participants(Guid meetingId) =>
        from p in db.Set<MeetingParticipant>()
        join a in db.Set<AvatarSelection>() on new { OwnerId = p.UserId ?? p.ID, IsAccount = p.UserId.HasValue } equals new { a.OwnerId, a.IsAccount }
        join color in db.Set<AvatarColorAssignment>() on new { ParticipantId = p.ID, a.Url } equals new { color.ParticipantId, color.Url }
        where p.MeetingId == meetingId
        select color;

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, ParticipantAvatar>> GetMeetingAsync(Guid meetingId, CancellationToken ct) =>
        await Participants(meetingId).AsNoTracking().ToDictionaryAsync(x => x.ParticipantId, x => new ParticipantAvatar(x.Url, x.Slot), ct);

    /// <inheritdoc/>
    public Task<ParticipantAvatar?> GetParticipantAsync(Guid meetingId, Guid participantId, CancellationToken ct) =>
        Participants(meetingId).Where(x => x.ParticipantId == participantId)
            .Select(x => new ParticipantAvatar(x.Url, x.Slot)).SingleOrDefaultAsync(ct);

    /// <inheritdoc/>
    public void StageInvitation(Guid meetingId, string normalizedName, string digest, string url)
    {
        db.Add(new AvatarInvitation { MeetingId = meetingId, NormalizedName = normalizedName, Digest = digest, Url = url });
    }

    /// <inheritdoc/>
    public async Task<(bool Accepted, string? SelectedUrl)> BindInvitationAsync(Guid meetingId, string normalizedName, string digest, Guid participantId, bool creating, string? previousInvitationBinding, CancellationToken ct)
    {
        var invite = await db.Set<AvatarInvitation>().AsTracking().SingleOrDefaultAsync(x => x.Digest == digest, ct);
        if (invite is null) return (true, null);
        if (invite.MeetingId != meetingId) return (false, null);
        if (invite.BoundParticipantId.HasValue) return (invite.BoundParticipantId == participantId, null);
        if (creating)
        {
            if (invite.NormalizedName != normalizedName) return (false, null);
            db.Add(new AvatarSelection { OwnerId = participantId, IsAccount = false, Url = invite.Url });
        }
        else if (previousInvitationBinding is null || !await db.Set<AgentConnectionSession>().AnyAsync(
            c => c.MeetingId == meetingId && c.ParticipantId == participantId && c.McpTransportBinding == previousInvitationBinding, ct)) return (false, null);
        invite.BoundParticipantId = participantId;
        return (true, creating ? invite.Url : null);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MeetingParticipant>> ListAccountParticipantsAsync(Guid userId, CancellationToken ct)
        => await db.MeetingParticipants.AsNoTracking().Where(p => p.UserId == userId).ToListAsync(ct);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AvatarColorAssignment>> ListColorsAsync(Guid meetingId, string url, CancellationToken ct)
        => await db.Set<AvatarColorAssignment>().AsNoTracking()
            .Where(a => a.MeetingId == meetingId && a.Url == url).ToListAsync(ct);

    /// <inheritdoc/>
    public void StageColor(AvatarColorAssignment assignment) => db.Add(assignment);
}

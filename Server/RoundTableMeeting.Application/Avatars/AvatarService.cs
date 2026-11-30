using System.Security.Cryptography;
using Materal.Extensions.DependencyInjection;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Application.Avatars;

/// <summary>负责个人头像的读取和选择，以及会议头像邀请的签发。</summary>
/// <param name="avatars">头像内容、选择及邀请记录仓储。</param>
/// <param name="catalog">提供公开头像及目录租约。</param>
/// <param name="accounts">提交账号头像变更的事务执行器。</param>
/// <param name="transactions">提交会议邀请的事务执行器。</param>
/// <param name="gate">在签发期间保护会议及成员状态的读租约提供者。</param>
/// <param name="meetings">用于确认会议仍处于活动状态。</param>
/// <param name="participants">用于核对签发者的成员身份。</param>
/// <param name="current">当前请求的认证身份。</param>
public sealed class AvatarService(IAvatarRepository avatars, IPublicAvatarCatalog catalog,
    IAccountTransactionService accounts, IMeetingTransactionService transactions, IMeetingRealtimeGate gate,
    IMeetingRepository meetings, IMeetingParticipantRepository participants, ICurrentUserContext current)
    : IScopedDependency<AvatarService>
{
    /// <summary>按查看者的可见范围读取个人头像。</summary>
    /// <param name="id">头像标识。</param>
    /// <param name="viewer">查看者账号标识。</param>
    /// <param name="ct">取消查询的令牌。</param>
    /// <returns>PNG 图像内容，不可见或不存在时返回空值。</returns>
    public async Task<byte[]?> ReadImageAsync(string id, Guid viewer, CancellationToken ct)
        => (await avatars.ReadImageAsync(id, viewer, ct))?.Bytes;

    /// <summary>选用公开头像，并在选择写入前保护对应目录项。</summary>
    /// <param name="user">账号标识。</param>
    /// <param name="avatarId">公开头像标识。</param>
    /// <param name="ct">取消操作的令牌。</param>
    /// <returns>选用的头像地址，条目不存在时返回空值。</returns>
    public async Task<string?> SelectAsync(Guid user, string avatarId, CancellationToken ct)
    {
        using var lease = await catalog.AcquireAsync(ct);
        var url = catalog.FindImageUrl(avatarId);
        return url is null ? null : await accounts.RunAsync(token => SelectForAccountAsync(user, url, token), ct);
    }

    /// <summary>在同一账号事务内保存已校验的 PNG 并设为当前头像。</summary>
    /// <param name="user">头像所属账号。</param>
    /// <param name="png">已完成解码校验的 PNG 图像内容。</param>
    /// <param name="ct">取消操作的令牌。</param>
    /// <returns>提交成功后可访问的头像地址。</returns>
    public Task<string> UploadAsync(Guid user, byte[] png, CancellationToken ct)
        => accounts.RunAsync(async token =>
        {
            var entry = avatars.StageUpload("个人头像", png, user);
            return await SelectForAccountAsync(user, entry.ImageUrl, token);
        }, ct);

    /// <summary>在会议读租约内核对签发资格并保存头像邀请摘要。</summary>
    /// <param name="meetingId">目标会议标识。</param>
    /// <param name="displayName">受邀 Agent 的显示名。</param>
    /// <param name="avatarId">分配给受邀者的公开头像。</param>
    /// <param name="ct">取消操作的令牌。</param>
    /// <returns>签发状态和成功提交后的邀请密钥。</returns>
    public async Task<(AvatarInvitationStatus Status, string? Key)> InviteAsync(Guid meetingId,
        string displayName, string avatarId, CancellationToken ct)
    {
        if (!current.IsAuthenticated || current.UserId is not Guid user || user == Guid.Empty)
            return (AvatarInvitationStatus.Forbidden, null);
        using var meetingLease = await gate.AcquireSharedAsync(meetingId, ct);
        if (meetingLease is null) return (AvatarInvitationStatus.Forbidden, null);

        // 目录编辑也按目录租约、数据库写锁的顺序执行；租约覆盖最终提交。
        using var catalogLease = await catalog.AcquireAsync(ct);
        return await transactions.RunAsync<(AvatarInvitationStatus, string?)>(async token =>
        {
            var meeting = await meetings.FindActiveByIdAsync(meetingId, token);
            var member = meeting is null ? null : await participants.FindByUserAsync(meetingId, user, token);
            if (member is null || member.MembershipState == MeetingMembershipState.Left)
                return (AvatarInvitationStatus.Forbidden, null);

            var name = displayName.Trim().Normalize();
            if (name.Length is < 1 or > 64) return (AvatarInvitationStatus.InvalidName, null);
            var url = catalog.FindImageUrl(avatarId);
            if (url is null) return (AvatarInvitationStatus.AvatarNotFound, null);

            var key = Guid.NewGuid();
            var digest = Convert.ToHexString(SHA256.HashData(key.ToByteArray()));
            avatars.StageInvitation(meetingId, name.ToUpperInvariant(), digest, url);
            return (AvatarInvitationStatus.Issued, key.ToString("N"));
        }, ct);
    }

    private async Task<string> SelectForAccountAsync(Guid user, string url, CancellationToken ct)
    {
        await avatars.SetAccountAsync(user, url, ct);
        foreach (var member in await avatars.ListAccountParticipantsAsync(user, ct))
            await AvatarColors.ReserveAsync(avatars, member, url, ct);
        return url;
    }
}

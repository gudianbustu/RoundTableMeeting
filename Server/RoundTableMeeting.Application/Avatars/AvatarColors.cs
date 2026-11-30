using RoundTableMeeting.Domain.Entities;
using RoundTableMeeting.Domain.Repositories;

namespace RoundTableMeeting.Application.Avatars;

/// <summary>在调用方的写事务内读取已有槽位并登记新分配。</summary>
public static class AvatarColors
{
    /// <summary>为参会者当前选择的头像保留会议内颜色。</summary>
    /// <param name="avatars">当前事务使用的头像仓储。</param>
    /// <param name="member">参会者身份。</param>
    /// <param name="url">头像地址，未选头像时为空。</param>
    /// <param name="ct">取消令牌。</param>
    public static async Task ReserveAsync(IAvatarRepository avatars, MeetingParticipant member, string? url, CancellationToken ct)
    {
        if (url is null) return;
        var existing = await avatars.ListColorsAsync(member.MeetingId, url, ct);
        var assignment = AvatarColorAssignment.Allocate(member, url, existing);
        if (assignment is not null) avatars.StageColor(assignment);
    }
}

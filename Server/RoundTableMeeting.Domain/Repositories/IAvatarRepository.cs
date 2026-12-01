using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>管理账号和参会者使用的头像，以及邀请与头像之间的绑定。</summary>
public interface IAvatarRepository
{
    /// <summary>登记上传的头像资源，由调用方的账号事务统一保存。</summary>
    /// <param name="name">目标名称。</param>
    /// <param name="png">PNG 图片字节。</param>
    /// <param name="ownerId">所有者标识。</param>
    /// <returns>包含新资源地址的头像条目。</returns>
    AvatarEntry StageUpload(string name, byte[] png, Guid ownerId);
    /// <summary>读取查看者有权访问的头像图像。</summary>
    /// <param name="id">头像的唯一标识。</param>
    /// <param name="viewer">查看者的用户标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>有权读取时返回图像内容，否则为 null。</returns>
    Task<AvatarImage?> ReadImageAsync(string id, Guid viewer, CancellationToken ct);
    /// <summary>设置用户账号选用的头像地址。</summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="url">地址。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    Task SetAccountAsync(Guid userId, string url, CancellationToken ct);
    /// <summary>读取用户账号选用的头像地址。</summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>账号选中的头像地址；尚未设置时为 null。</returns>
    Task<string?> GetAccountAsync(Guid userId, CancellationToken ct);
    /// <summary>读取会议各参会者的头像和颜色分配。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>以参会者标识为键的头像信息。</returns>
    Task<IReadOnlyDictionary<Guid, ParticipantAvatar>> GetMeetingAsync(Guid meetingId, CancellationToken ct);
    /// <summary>查询该参会者在本会议中的头像和颜色分配。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>参会者头像；没有匹配结果时为 null。</returns>
    Task<ParticipantAvatar?> GetParticipantAsync(Guid meetingId, Guid participantId, CancellationToken ct);
    /// <summary>为指定会议和参会名称登记头像邀请，由会议事务统一保存。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="normalizedName">规范化的名称。</param>
    /// <param name="digest">摘要值。</param>
    /// <param name="url">地址。</param>
    void StageInvitation(Guid meetingId, string normalizedName, string digest, string url);
    /// <summary>校验头像邀请并与已解析出的参会身份绑定。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="normalizedName">规范化的名称。</param>
    /// <param name="digest">摘要值。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="creating">是否正在创建新的参会身份。</param>
    /// <param name="previousInvitationBinding">上一次邀请绑定。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>是否接受绑定，以及本次为新成员选用的头像地址。</returns>
    Task<(bool Accepted, string? SelectedUrl)> BindInvitationAsync(Guid meetingId, string normalizedName, string digest, Guid participantId, bool creating, string? previousInvitationBinding, CancellationToken ct);

    /// <summary>读取账号在各会议中的参会身份，包括已经离会的成员。</summary>
    /// <param name="userId">账号标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>受账号头像变更影响的参会者。</returns>
    Task<IReadOnlyList<MeetingParticipant>> ListAccountParticipantsAsync(Guid userId, CancellationToken ct);

    /// <summary>读取指定会议和头像的历史颜色分配。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="url">头像地址。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>已占用的颜色槽位和参会身份。</returns>
    Task<IReadOnlyList<AvatarColorAssignment>> ListColorsAsync(Guid meetingId, string url, CancellationToken ct);

    /// <summary>在当前事务中登记领域规则产生的分配。</summary>
    /// <param name="assignment">新的头像颜色分配。</param>
    void StageColor(AvatarColorAssignment assignment);
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RoundTableMeeting.Domain.Entities;

namespace RoundTableMeeting.Domain.Repositories;

/// <summary>按用户或参会名称查询会议成员，并核对名称是否已被使用。</summary>
public interface IMeetingParticipantRepository
{
	/// <summary>查找用户在指定会议中的参会身份。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="userId">用户标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>会议中的参会身份及成员状态；没有匹配结果时为 null。</returns>
	Task<MeetingParticipant?> FindByUserAsync(Guid meetingId, Guid userId, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>按规范化显示名查找会议成员。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="normalizedDisplayName">规范化的显示名。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>会议中的参会身份及成员状态；没有匹配结果时为 null。</returns>
	Task<MeetingParticipant?> FindByNormalizedNameAsync(Guid meetingId, string normalizedDisplayName, CancellationToken cancellationToken = default(CancellationToken));

	/// <summary>检查规范化显示名是否已被会议成员占用。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="normalizedDisplayName">规范化的显示名。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>同一会议已存在该规范化名称时为 true。</returns>
	Task<bool> IsNameTakenAsync(Guid meetingId, string normalizedDisplayName, CancellationToken cancellationToken = default(CancellationToken));

    /// <summary>取得当前绑定在指定房间的成员记录。</summary>
    /// <param name="meetingId">房间标识。</param>
    /// <param name="participantId">参会成员标识。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>当前绑定的成员。</returns>
    Task<MeetingParticipant> GetMemberAsync(Guid meetingId, Guid participantId, CancellationToken ct);

    /// <summary>仅刷新现有插件的心跳，不触发会话控制指令。</summary>
    /// <param name="member">已核对资格和模式的成员。</param>
    /// <param name="ct">取消令牌。</param>
    Task SaveHeartbeatAsync(MeetingParticipant member, CancellationToken ct);

	/// <summary>列出指定会议的参会成员记录。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>该会议的参会者列表。</returns>
	Task<IReadOnlyList<MeetingParticipant>> ListAsync(Guid meetingId, CancellationToken cancellationToken = default(CancellationToken));
}

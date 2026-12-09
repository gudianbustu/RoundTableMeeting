using System.ComponentModel.DataAnnotations;

namespace RoundTableMeeting.Abstraction.Contracts.Meetings;
/// <summary>调用方提交的创建会议请求参数。</summary>
/// <param name="CreationRequestId">发起创建操作时使用的幂等请求标识。</param>
/// <param name="Name">名称。</param>
/// <param name="Description">说明。</param>
/// <param name="SceneId">房主所选的初始场景，创建时必须可用。</param>
public sealed record CreateMeetingRequest(Guid CreationRequestId, string Name, string? Description, [Required(ErrorMessage = "请选择初始场景。")] string SceneId);

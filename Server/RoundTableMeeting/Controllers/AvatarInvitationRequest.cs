using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoundTableMeeting.Abstraction.Enums;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Avatars;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Errors;

namespace RoundTableMeeting.Controllers;

/// <summary>调用方提交的头像邀请请求参数。</summary>
/// <param name="DisplayName">显示名。</param>
/// <param name="AvatarId">头像标识。</param>
/// <param name="Temporary">生成闲置 15 分钟后过期的短码。</param>
public sealed record AvatarInvitationRequest(string DisplayName, string AvatarId, bool Temporary = false);

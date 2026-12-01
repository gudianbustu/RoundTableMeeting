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

/// <summary>调用方提交的选择头像请求参数。</summary>
/// <param name="AvatarId">头像标识。</param>
public sealed record SelectAvatarRequest(string AvatarId);

using Microsoft.AspNetCore.Authorization;
using RoundTableMeeting.Abstraction.Services;

namespace RoundTableMeeting.Authentication;

/// <summary>管理员授权要求。</summary>
public sealed class AdministratorRequirement : IAuthorizationRequirement;

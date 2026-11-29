using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RoundTableMeeting.IntegrationTests.Controllers;

/// <summary>
/// 表示永远不会满足的授权要求
/// </summary>
public sealed class AlwaysForbiddenRequirement : IAuthorizationRequirement;

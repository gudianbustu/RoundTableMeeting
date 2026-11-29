using Microsoft.AspNetCore.Authorization;
using RoundTableMeeting.Abstraction.Services;

namespace RoundTableMeeting.Authentication;

public sealed class AdministratorRequirement : IAuthorizationRequirement;

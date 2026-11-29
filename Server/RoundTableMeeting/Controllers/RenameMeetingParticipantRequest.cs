using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoundTableMeeting.Abstraction.Enums;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Errors;
using RoundTableMeeting.Meetings;

namespace RoundTableMeeting.Controllers;

/// <summary>调用方提交的重命名会议中的参会身份及成员状态请求参数。</summary>
/// <param name="DisplayName">显示名。</param>
public sealed record RenameMeetingParticipantRequest(string DisplayName);

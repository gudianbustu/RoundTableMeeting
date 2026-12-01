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

/// <summary>调用方提交的头像上传请求参数。</summary>
public sealed class AvatarUploadRequest {
    /// <summary>文件。</summary>
    public required IFormFile File { get; init; } }

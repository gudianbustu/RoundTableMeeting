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

/// <summary>调用方提交的头像库头像上传请求参数。</summary>
public sealed class LibraryAvatarUploadRequest {
    /// <summary>分组。</summary>
    public string Group { get; init; } = "自定义";
    /// <summary>名称。</summary>
    public required string Name { get; init; }
    /// <summary>文件。</summary>
    public required IFormFile File { get; init; } }

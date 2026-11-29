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

/// <summary>提供头像库相关的 HTTP 接口。</summary>
/// <param name="library">头像库。</param>
/// <param name="avatars">头像仓储。</param>
/// <param name="meetings">会议工作台服务。</param>
/// <param name="current">当前用户上下文。</param>
[ApiController, Route("api/avatars"), Authorize]
public sealed class AvatarsController(PublicAvatarLibrary library, IAvatarRepository avatars, IMeetingWorkspaceService meetings, ICurrentUserContext current) : ControllerBase
{
    /// <summary>列出可访问的条目。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含头像条目列表的 HTTP 响应。</returns>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AvatarEntry>>> List(CancellationToken ct)
    {
        using var lease = await library.AcquireAsync(ct);
        return Ok(library.Catalog().SelectMany(g => g.Items).ToArray());
    }

    /// <summary>读取头像分组及其中的头像。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含头像分组列表的 HTTP 响应。</returns>
    [HttpGet("groups"), Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<IReadOnlyList<AvatarGroup>>> Groups(CancellationToken ct)
    {
        using var lease = await library.AcquireAsync(ct);
        return Ok(library.Catalog());
    }

    /// <summary>处理头像库编辑请求。</summary>
    /// <param name="edit">应用到头像库的编辑指令。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含处理头像库编辑请求结果的 HTTP 响应。</returns>
    [HttpPost("groups"), Authorize(Policy = "AdminOnly"), RequireBrowserOrigin(true)]
    public async Task<IActionResult> Edit(LibraryEdit edit, CancellationToken ct)
    {
        using var lease = await library.AcquireAsync(ct);
        try { library.Edit(edit); return NoContent(); }
        catch (LibraryError error) { return StatusCode(error.Status, new { message = error.Message }); }
    }

    /// <summary>读取公开头像库中的图像。</summary>
    /// <param name="group">目标分组。</param>
    /// <param name="file">文件。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含读取公开头像库中的图像结果的 HTTP 响应。</returns>
    [HttpGet("/Avatars/{group}/{file}"), AllowAnonymous]
    public async Task<IActionResult> PublicImage(string group, string file, CancellationToken ct)
    {
        using var lease = await library.AcquireAsync(ct);
        var image = library.Open(group, file);
        if (image is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=86400";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(image.Value.Stream, image.Value.Type);
    }

    /// <summary>读取头像图像。</summary>
    /// <param name="id">目标记录的唯一标识。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含读取头像图像结果的 HTTP 响应。</returns>
    [HttpGet("{id}/image")]
    public async Task<IActionResult> Image(string id, CancellationToken ct)
    {
        if (current.UserId is not Guid viewer) return Unauthorized();
        var image = await avatars.ReadImageAsync(id, viewer, ct);
        if (image is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=86400";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(image.Bytes, "image/png");
    }

    /// <summary>添加条目。</summary>
    /// <param name="request">头像库头像上传请求。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含头像条目的 HTTP 响应。</returns>
    [HttpPost, Authorize(Policy = "AdminOnly"), RequireBrowserOrigin(false), Consumes("multipart/form-data"), RequestSizeLimit(AvatarUpload.MaxBytes + 65536)]
    public async Task<ActionResult<AvatarEntry>> Add([FromForm] LibraryAvatarUploadRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (name.Length is < 1 or > 64) return Invalid("invalid_avatar_name");
        var png = await AvatarUpload.ReadAsync(request.File, ct);
        if (png is null) return Invalid("invalid_avatar_file");
        using var lease = await library.AcquireAsync(ct);
        try
        {
            var entry = library.Add(request.Group, name, png);
            return Created(entry.ImageUrl, entry);
        }
        catch (LibraryError error) { return StatusCode(error.Status, new { message = error.Message }); }
    }

    /// <summary>设置当前使用的头像。</summary>
    /// <param name="request">选择头像请求。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含已选头像结果的 HTTP 响应。</returns>
    [HttpPut("/api/account/avatar"), RequireBrowserOrigin(true)]
    public async Task<ActionResult<SelectedAvatarResult>> Select(SelectAvatarRequest request, CancellationToken ct)
    {
        if (current.UserId is not Guid user) return Unauthorized();
        using var lease = await library.AcquireAsync(ct);
        var entry = library.Find(request.AvatarId);
        if (entry is null) return NotFound();
        await avatars.SetAccountAsync(user, entry.ImageUrl, ct);
        return Ok(new SelectedAvatarResult(entry.ImageUrl));
    }

    /// <summary>接收并保存会议附件。</summary>
    /// <param name="request">头像上传请求。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含已选头像结果的 HTTP 响应。</returns>
    [HttpPost("/api/account/avatar"), RequireBrowserOrigin(false), Consumes("multipart/form-data"), RequestSizeLimit(AvatarUpload.MaxBytes + 65536)]
    public async Task<ActionResult<SelectedAvatarResult>> Upload([FromForm] AvatarUploadRequest request, CancellationToken ct)
    {
        if (current.UserId is not Guid user) return Unauthorized();
        var png = await AvatarUpload.ReadAsync(request.File, ct);
        if (png is null) return Invalid("invalid_avatar_file");
        var entry = await avatars.SaveUploadAsync("个人头像", png, user, ct);
        return Ok(new SelectedAvatarResult(entry.ImageUrl));
    }

    /// <summary>创建会议邀请。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="request">头像邀请请求。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含头像邀请结果的 HTTP 响应。</returns>
    [HttpPost("/api/meetings/{meetingId:guid}/agent-invitations"), RequireBrowserOrigin(true)]
    public async Task<ActionResult<AvatarInvitationResult>> Invite(Guid meetingId, AvatarInvitationRequest request, CancellationToken ct)
    {
        var permission = await meetings.InvitationAsync(meetingId, ct);
        if (permission.Status != MeetingOperationStatus.Success) return Forbid();
        var name = request.DisplayName.Trim().Normalize();
        if (name.Length is < 1 or > 64) return Invalid("invalid_display_name");
        using var lease = await library.AcquireAsync(ct);
        var entry = library.Find(request.AvatarId);
        if (entry is null) return NotFound();
        var key = Guid.NewGuid();
        var digest = Convert.ToHexString(SHA256.HashData(key.ToByteArray()));
        await avatars.CreateInvitationAsync(meetingId, name.ToUpperInvariant(), digest, entry.ImageUrl, ct);
        Response.Headers.CacheControl = "no-store";
        return Ok(new AvatarInvitationResult(key.ToString("N")));
    }

    private ActionResult Invalid(string code) => (ActionResult)ApiProblemDetailsWriter.CreateResult(HttpContext, 400, code);
}

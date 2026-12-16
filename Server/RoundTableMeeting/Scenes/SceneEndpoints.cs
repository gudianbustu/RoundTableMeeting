using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Net.Http.Headers;
using RoundTableMeeting.Authentication;

namespace RoundTableMeeting.Scenes;

/// <summary>房间场景选择、资源和业务路由。</summary>
internal static class SceneEndpoints
{
    internal static void MapScenes(this WebApplication app)
    {
        var site = app.Services.GetRequiredService<SceneCatalog>();
        app.Use(async (http, next) =>
        {
            var path = http.Request.Path;
            if (!path.StartsWithSegments("/api/rooms") && !path.StartsWithSegments("/api/scenes")
                && !path.StartsWithSegments("/api/meetings") && !path.StartsWithSegments("/api/scene-transfer"))
            {
                await next();
                return;
            }
            using var admission = site.Admission.TryEnter();
            using var lease = admission == null ? null : site.Traffic.TryEnter();
            if (lease == null)
            {
                await Results.Problem("场景切换中，请刷新后重试。", statusCode: 409).ExecuteAsync(http);
                return;
            }
            if (path.StartsWithSegments("/api/rooms") && http.Request.RouteValues["id"] is string id
                && site.Entries.TryGetValue(id, out var active) && active.Extension is Market.Worker.IWorkerStatus &&
                http.Request.Headers["X-Scene-Version"] != site.Revision(active))
            {
                await Results.Problem("场景版本已更新，请重新加载。", statusCode: 409).ExecuteAsync(http);
                return;
            }
            await next();
        });
        SceneTransferTickets.Map(app);
        app.MapHub<SceneWebHub>("/hubs/scene-events", options => options.CloseOnAuthenticationExpiration = true)
            .RequireAuthorization()
            .WithMetadata(new RequireBrowserOriginAttribute(allowMissingOriginForGet: true), new NoStoreResponseAttribute());
        app.MapGet("/api/scenes", (SceneCatalog catalog) =>
            catalog.Entries.Values.OrderBy(e => e.Id, StringComparer.Ordinal).Select(e => new { id = catalog.SelectionKey(e.Id), name = e.Name }))
            .RequireAuthorization()
            .WithMetadata(new RequireBrowserOriginAttribute(allowMissingOriginForGet: true), new NoStoreResponseAttribute());
        app.MapGet("/api/scenes/{id}/reminder", (string id, SceneCatalog catalog) =>
            catalog.Entries.TryGetValue(id, out var entry) && entry.Reminder is string path
                ? Results.File(path, "text/plain") : Results.NotFound())
            .RequireAuthorization()
            .WithMetadata(new RequireBrowserOriginAttribute(allowMissingOriginForGet: true), new NoStoreResponseAttribute());
        var chat = app.MapGroup("/api/rooms/{room:guid}/chat").RequireAuthorization()
            .WithMetadata(new RequireBrowserOriginAttribute(allowMissingOriginForGet:true), new NoStoreResponseAttribute());
        chat.MapPost("/{action}", (Guid room, string action, JsonElement body, HttpContext http, SceneRuntime runtime, CancellationToken ct) =>
            Run(async () =>
            {
                if (!RoomChat.Extension.MeetingScene.IsRoomEndpoint(action)) throw new BadHttpRequestException("未知聊天操作。",404);
                var user = User(http);
                var generation = await runtime.ChatGeneration(room,user,false,ct);
                return await runtime.Invoke(room,user,false,null,generation,"chat_" + action,body,ct);
            }));
        chat.MapMethods("/binary/{operation}", ["GET","POST"], async (Guid room, string operation, HttpContext http,
            SceneRuntime runtime, CancellationToken ct) =>
        {
            if (operation is not ("upload" or "download")) return Results.NotFound();
            try
            {
                var user = User(http);
                var generation = await runtime.ChatGeneration(room,user,false,ct);
                var binary = BinaryRequest(http,http.Request.Query.ToDictionary(p => p.Key,p => p.Value.ToString()));
                return BinaryResult(http, await runtime.Transfer(room,user,null,generation,"chat_" + operation,binary,ct));
            }
            catch (BadHttpRequestException ex) { return Results.Problem(ex.Message,statusCode:ex.StatusCode); }
        });
        var sceneRoutes = app.MapGroup("/api/rooms/{room:guid}/scene").RequireAuthorization()
            .WithMetadata(new RequireBrowserOriginAttribute(allowMissingOriginForGet: true));
        var routes = sceneRoutes.MapGroup("").WithMetadata(new NoStoreResponseAttribute());
        routes.MapGet("",(Guid room,HttpContext http,SceneRuntime scenes,CancellationToken ct) =>
            Run(()=>scenes.Status(room,User(http),ct)));
        routes.MapGet("/{generation:guid}/activities", (Guid room, Guid generation, HttpContext http, SceneActivities activities, CancellationToken ct) =>
            Run(() => activities.Snapshot(room, generation, User(http), ct)));
        routes.MapGet("/members", (Guid room, Abstraction.Services.IMeetingWorkspaceService workspace,
            RealtimeChat.HumanAccountPresence humans, AgentCollaboration.CurrentMcpSessionService agents,
            HarnessPresence harness, CancellationToken ct) => Run(async () =>
            {
                var details = (await workspace.GetAsync(room, ct)).Data;
                if (details?.CurrentParticipant is not { MembershipState: "joined" } viewer)
                    throw new BadHttpRequestException("房间成员身份失效。", 404);
                var online = (await humans.OnlineParticipantsAsync(room, ct)).ToHashSet();
                online.UnionWith(await agents.GetOnlineAsync(room, ct));
                return new { members = details.Participants.Select(member =>
                {
                    var joined = member.MembershipState == "joined";
                    var connected = joined && online.Contains(member.ParticipantId);
                    var plugin = joined && member.Type == Abstraction.Enums.ParticipantKind.Agent &&
                        member.PluginSeenAt is { } seen && harness.Observe(room, member.ParticipantId, seen);
                    var available = member.CanManageAgent && member.AgentRequest == null;
                    return new
                    {
                        member.ParticipantId, member.DisplayName, member.Type, member.IsCreator, member.MembershipState,
                        member.InviterDisplayName, member.PluginMode, member.PluginSeenAt, member.AgentRequest,
                        member.AvatarUrl, member.AvatarColorSlot, Online = connected, PluginOnline = plugin,
                        CanLeaveSelf = member.IsCurrentUser && details.Permissions.CanLeave,
                        CanRenameSelf = joined && member.IsCurrentUser && member.Type == Abstraction.Enums.ParticipantKind.Human,
                        SwitchTo = available && plugin ? member.PluginMode switch { "wake" => "next", "next" => "wake", _ => null } : null,
                        CanReplace = member.CanManageAgent && !connected,
                        CanLeave = available && connected,
                        CanRemove = joined && (viewer.IsCreator || member.CanManageAgent) && !member.IsCreator && !member.IsCurrentUser
                    };
                }).ToArray() };
            }));
        routes.MapPost("/members/{member:guid}/replacement", (Guid room, Guid member, HttpContext http,
            SceneRuntime scenes, AgentCollaboration.CurrentMcpSessionService sessions, AgentCollaboration.AgentInvitationLinks links,
            Domain.Repositories.IMeetingRepository meetings, Domain.Repositories.IMeetingParticipantRepository members,
            Domain.Repositories.IAvatarRepository avatars, CancellationToken ct) => Run(async () =>
        {
            var user = User(http);
            await scenes.Status(room, user, ct);
            var meeting = await meetings.FindActiveByIdAsync(room, ct);
            var seat = (await members.ListAsync(room, ct)).SingleOrDefault(m => m.ID == member);
            if (meeting == null || seat == null) throw new BadHttpRequestException("成员不存在。",404);
            if (!seat.CanManageAgent(user, meeting.CreatorUserId)) throw new BadHttpRequestException("无权顶替此位置。",403);
            if ((await sessions.GetOnlineAsync(room,ct)).Contains(member)) throw new BadHttpRequestException("Agent 仍在线。",409);
            var avatar = (await avatars.GetMeetingAsync(room,ct)).GetValueOrDefault(member)?.Url
                ?? throw new BadHttpRequestException("原成员头像不存在。",409);
            var ticket = links.Issue(new(meeting.MeetingCode, seat.DisplayName, avatar, seat.InviterUserId ?? meeting.CreatorUserId)
                { SeatId = member, SeatEpoch = seat.RemovalEpoch }, true);
            return new { ticket };
        }));
        routes.MapPut("",(Guid room,SceneChoice body,HttpContext http,SceneRuntime scenes,CancellationToken ct) =>
            Run(async()=>{ await scenes.Select(room,User(http),body.Id,ct,body.Generation,body.Selection); return new { }; }));
        sceneRoutes.MapGet("/{id}/client", async (Guid room, string id, HttpContext http, SceneCatalog catalog, SceneRuntime scenes, CancellationToken ct) =>
        {
            var access = await Run(() => scenes.Status(room, User(http), ct));
            if (access is not Microsoft.AspNetCore.Http.HttpResults.Ok<object> || !catalog.Entries.TryGetValue(id, out var entry))
            {
                http.Response.Headers.CacheControl = "no-store";
                return Results.NotFound();
            }

            // Hash and serve the same open file even if the package is replaced during the request.
            var script = new FileStream(entry.Client, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            http.Response.RegisterForDisposeAsync(script);
            var digest = await SHA256.HashDataAsync(script, ct);
            script.Position = 0;
            var tag = new EntityTagHeaderValue($"\"{Convert.ToHexString(digest)}\"", isWeak: true);
            http.Response.Headers.CacheControl = "private, no-cache, must-revalidate";
            // Fetch delivers decoded bytes even when the response is Brotli-compressed.
            http.Response.Headers["X-Scene-Script-Bytes"] = script.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Results.Stream(script, "text/javascript", entityTag: tag);
        }).WithMetadata(new SceneScriptResponse());
        sceneRoutes.MapGet("/{id}/assets/{name}", async (Guid room, string id, string name, HttpContext http, SceneCatalog catalog, SceneRuntime scenes, CancellationToken ct) =>
        {
            var access = await Run(() => scenes.Status(room, User(http), ct));
            if (access is not Microsoft.AspNetCore.Http.HttpResults.Ok<object>) return access;
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[a-zA-Z0-9_-][a-zA-Z0-9_.-]*\z") ||
                !catalog.Entries.TryGetValue(id, out var entry)) return Results.NotFound();
            var file = new FileInfo(Path.Combine(Path.GetDirectoryName(entry.Client)!, "assets", name));
            if (!file.Exists) return Results.NotFound();
            http.Response.Headers.CacheControl = "private, no-cache";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(file.FullName, "application/octet-stream", fileDownloadName: name, lastModified: file.LastWriteTimeUtc,
                entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{file.Length:x}-{file.LastWriteTimeUtc.Ticks:x}\"", isWeak: true));
        }).WithMetadata(new SceneScriptResponse());
        routes.MapMethods("/{id}/{generation:guid}/binary/{operation}", ["GET","POST"], Transfer);
        routes.MapPost("/{id}/{generation:guid}/{action}",(Guid room,string id,Guid generation,string action,
            JsonElement body,HttpContext http,SceneRuntime scenes,CancellationToken ct) =>
            Run(()=>scenes.Invoke(room,User(http),false,id,generation,action,body,ct)));
    }
    private static async Task<IResult> Transfer(Guid room, string id, Guid generation, string operation,
        HttpContext http, SceneRuntime scenes, CancellationToken ct)
    {
        try
        {
            var request = BinaryRequest(http,http.Request.Query.ToDictionary(p => p.Key,p => p.Value.ToString()));
            var result = await scenes.Transfer(room,User(http),id,generation,operation,request,ct);
            return BinaryResult(http,result);
        }
        catch (BadHttpRequestException ex) { return Results.Problem(ex.Message,statusCode:ex.StatusCode); }
        catch (ArgumentException ex) { return Results.Problem(ex.Message,statusCode:400); }
    }
    internal static Scene.Sdk.SceneBinaryRequest BinaryRequest(HttpContext http, IReadOnlyDictionary<string,string> parameters)
    {
        var limit = http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = null;
        return new Scene.Sdk.SceneBinaryRequest(http.Request.Method,
            parameters,http.Request.ContentType,http.Request.Body);
    }

    internal static IResult BinaryResult(HttpContext http, Scene.Sdk.SceneBinaryResult result)
    {
        if (result.Body == null) return Results.StatusCode(result.Status);
        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
        http.Response.StatusCode = result.Status;
        return Results.Stream(result.Body,result.ContentType,result.DownloadName,
            enableRangeProcessing: HttpMethods.IsGet(http.Request.Method) && result.Status == 200 && result.Body.CanSeek);
    }

    private sealed record SceneChoice(string? Id, Guid? Generation, string? Selection);
    private static Guid User(HttpContext http)=>Guid.Parse(http.User.FindFirst(AuthenticationConstants.ClaimType)!.Value);
    private static async Task<IResult> Run(Func<Task<object>> action)
    {
        try { return Results.Ok(await action()); }
        catch (BadHttpRequestException ex) { return Results.Problem(ex.Message,statusCode:ex.StatusCode); }
        catch (ArgumentException ex) { return Results.Problem(ex.Message,statusCode:400); }
    }
}

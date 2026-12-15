using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using RoundTableMeeting.Abstraction.Contracts.Meetings;
using RoundTableMeeting.AgentCollaboration;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Scene.Sdk;
using System.Security.Cryptography;
using System.Text.Json;

namespace RoundTableMeeting.Scenes;

/// <summary>为当前参会连接签发并验证限时、限定操作的传输凭据。</summary>
internal static class SceneTransferTickets
{
    private const string Path = "/api/scene-transfer";
    private sealed record Binding(Guid Session, Guid Connection, Guid Room, Guid Member, Guid Generation, SceneTransferIntent Intent);

    private static ITimeLimitedDataProtector Protector(IServiceProvider services) =>
        services.GetRequiredService<IDataProtectionProvider>().CreateProtector("RoundTable.SceneTransfer.v1").ToTimeLimitedDataProtector();

    internal static object Issue(IServiceProvider services, Guid session, Guid connection, Guid room, Guid member,
        Guid generation, SceneTransferIntent intent)
    {
        if (intent.Method is not ("GET" or "POST") || string.IsNullOrWhiteSpace(intent.Operation))
            throw new ArgumentException("扩展请求的传输操作无效。");
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(2);
        var binding = new Binding(session,connection,room,member,generation,intent);
        var token = WebEncoders.Base64UrlEncode(Protector(services).Protect(JsonSerializer.SerializeToUtf8Bytes(binding),expiresAt));
        if (token.Length + 7 > 16000) throw new ArgumentException("传输参数过长。");
        var site = services.GetRequiredService<MeetingSiteAddress>().PublicUrl;
        return new { url = site?.TrimEnd('/') + Path, method = intent.Method, bearerToken = token, expiresAt };
    }

    internal static void Map(WebApplication app) => app.MapMethods(Path, ["GET","POST"], Redeem).AllowAnonymous();

    private static async Task Redeem(HttpContext http, CurrentMcpSessionService sessions, SceneRuntime scenes, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        var auth = http.Request.Headers.Authorization.ToString();
        if (!auth.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase) || auth.Length > 16000)
        { http.Response.StatusCode = 401; return; }
        Binding binding;
        try
        {
            var bytes = Protector(http.RequestServices).Unprotect(WebEncoders.Base64UrlDecode(auth[7..]),out _);
            binding = JsonSerializer.Deserialize<Binding>(bytes)!;
        }
        catch (Exception e) when (e is FormatException or CryptographicException or JsonException)
        { http.Response.StatusCode = 401; return; }
        if (binding.Intent.Method != http.Request.Method || http.Request.Query.Count != 0)
        { http.Response.StatusCode = 401; return; }
        try
        {
            await sessions.ExecuteAsync(McpTransportSessionKey.FromDigest(binding.Session.ToByteArray()),binding.Connection,async (connection,token) =>
            {
                if (connection.MeetingId != binding.Room || connection.ParticipantId != binding.Member)
                    throw new McpOperationException("connection_unavailable");
                var request = SceneEndpoints.BinaryRequest(http,binding.Intent.Parameters);
                var activities = http.RequestServices.GetRequiredService<SceneActivities>();
                var transfer = await activities.StartTransfer(binding.Room,binding.Generation,binding.Member,binding.Intent);
                var original = http.RequestAborted;
                try
                {
                    var result = await scenes.Transfer(binding.Room,binding.Member,null,binding.Generation,binding.Intent.Operation,request,token,agent:true);
                    http.RequestAborted = token;
                    await SceneEndpoints.BinaryResult(http,result).ExecuteAsync(http);
                }
                finally
                {
                    http.RequestAborted = original;
                    if (transfer != null) await activities.End(binding.Room, w => w.View.ActivityId == transfer.ActivityId);
                }
                return true;
            },ct);
        }
        catch (McpOperationException) when (!http.Response.HasStarted) { http.Response.StatusCode = 401; }
        catch (BadHttpRequestException e) when (!http.Response.HasStarted) { await Results.Problem(e.Message,statusCode:e.StatusCode).ExecuteAsync(http); }
        catch (ArgumentException e) when (!http.Response.HasStarted) { await Results.Problem(e.Message,statusCode:400).ExecuteAsync(http); }
    }
}

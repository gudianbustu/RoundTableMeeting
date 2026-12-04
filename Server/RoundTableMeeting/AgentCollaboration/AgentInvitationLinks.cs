using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Caching.Memory;
using ModelContextProtocol;
using RoundTableMeeting.Application.Avatars;
using RoundTableMeeting.Repository.Sqlite.Configuration;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>签发与解析内存短码和永久签名邀请。</summary>
/// <param name="options">包含站点数据目录的数据库配置。</param>
/// <param name="cache">本站临时邀请缓存，每次命中续期。</param>
internal sealed class AgentInvitationLinks(IOptions<SqliteDatabaseOptions> options, IMemoryCache cache)
{
    private readonly Lazy<byte[]> key = new(() => LoadKey(options.Value.ConnectionString));

    private static byte[] LoadKey(string connectionString)
    {
        var directory = SqlitePathResolver.GetDatabaseDirectory(SqlitePathResolver.NormalizeConnectionString(connectionString));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "agent-invitation-v1.key");
        if (File.Exists(path)) return ReadKey(path);
        var temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            var settings = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) settings.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var file = new FileStream(temporary, settings))
            {
                file.Write(RandomNumberGenerator.GetBytes(32));
                file.Flush(true);
            }
            try { File.Move(temporary, path); }
            catch (IOException) when (File.Exists(path)) { }
            return ReadKey(path);
        }
        finally { File.Delete(temporary); }
    }

    private static byte[] ReadKey(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length != 32) throw new InvalidDataException("Invalid invitation signing key.");
        return bytes;
    }

    internal string Issue(AgentInvitation invite, bool temporary = false)
    {
        if (temporary)
        {
            var code = "s-" + RandomNumberGenerator.GetString("23456789ABCDEFGHJKLMNPQRSTUVWXYZ", 20);
            cache.Set(code, invite, new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromMinutes(15) });
            return code;
        }
        var payload = JsonSerializer.SerializeToUtf8Bytes(invite);
        return WebEncoders.Base64UrlEncode(payload) + "." + WebEncoders.Base64UrlEncode(HMACSHA256.HashData(key.Value, payload));
    }

    internal static (Uri Site, string Ticket) Parse(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || !uri.AbsolutePath.EndsWith("/agent/invite", StringComparison.Ordinal)
            || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0) throw new McpException("invalid_invitation");
        var site = PeerTransport.Normalize(new Uri(uri, "../").AbsoluteUri);
        var query = QueryHelpers.ParseQuery(uri.Query);
        if (!query.TryGetValue("t", out var values) || values.Count != 1 || string.IsNullOrEmpty(values[0]))
            throw new McpException("invalid_invitation");
        return (site, values[0]!);
    }

    internal AgentInvitation Verify(string ticket)
    {
        if (ticket.StartsWith("s-", StringComparison.Ordinal) && !ticket.Contains('.'))
            return cache.Get<AgentInvitation>(ticket) ?? throw new McpException("temporary_invitation_expired");

        var parts = ticket.Split('.');
        if (parts.Length != 2 || ticket.Length > 8192) throw new McpException("invalid_invitation");
        try
        {
            var payload = WebEncoders.Base64UrlDecode(parts[0]);
            var signature = WebEncoders.Base64UrlDecode(parts[1]);
            if (!CryptographicOperations.FixedTimeEquals(signature, HMACSHA256.HashData(key.Value, payload)))
                throw new McpException("invalid_invitation");
            var invite = JsonSerializer.Deserialize<AgentInvitation>(payload);
            return invite is not null && invite.InviterUserId != Guid.Empty ? invite : throw new McpException("invalid_invitation");
        }
        catch (Exception e) when (e is FormatException or JsonException)
        { throw new McpException("invalid_invitation"); }
    }
}

using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.Repository.Sqlite.Database;
using static RoundTableMeeting.Market.MarketState;

namespace RoundTableMeeting.Market;

/// <summary>显式公开本站选择的插件快照，访客读取不依赖 GitHub 或内部房间状态。</summary>
/// <param name="state">市场快照。</param>
/// <param name="db">用户账号查询。</param>
/// <param name="user">当前站点身份。</param>
/// <param name="admin">当前管理员权限。</param>
internal sealed class CommunityDirectory(MarketState state, RoundTableMeetingDbContext db,
    ICurrentUserContext user, IAdministratorAccessService admin)
{
    internal sealed record Feedback(long RepositoryId, string Id, bool? Recommended, string? Comment);

    internal static void MapRoutes(WebApplication app)
    {
        var routes = app.MapGroup("/api/community").WithMetadata(new NoStoreResponseAttribute());
        routes.MapGet("", (CommunityDirectory directory, CancellationToken ct) => directory.BrowseAsync(ct))
            .AllowAnonymous().WithMetadata(new RequireBrowserOriginAttribute(allowMissingOriginForGet: true));
        foreach (var action in new[] { "review", "withdraw" })
            routes.MapPost("/" + action, (CommunityDirectory directory, Feedback input, CancellationToken ct) =>
                    directory.ReviewAsync(input, action == "withdraw", ct))
                .RequireAuthorization().WithMetadata(new RequireBrowserOriginAttribute(requireJsonBody: true));
    }

    internal static Snapshot Publish(Snapshot snapshot, MarketSource source, MarketEndpoints.Command input, bool publish)
    {
        var entries = snapshot.Published.Where(p => p.RepositoryId != source.RepositoryId || p.Plugin.Id != input.Id).ToList();
        if (publish)
        {
            var plugin = source.Plugins.SingleOrDefault(p => p.Id == input.Id && p.Version == input.Version);
            if (plugin == null || input.Fingerprint != source.Fingerprint)
                throw new InvalidDataException("待公开的插件版本或指纹已变化，请重新查看。");
            foreach (var package in plugin.Packages) package.Verify(plugin);
            entries.Add(new(source.RepositoryId, source.Repository, source.Fingerprint, plugin, input.Reason?.Trim() ?? ""));
        }
        return snapshot with { Published = entries.ToArray() };
    }

    private async Task<object> BrowseAsync(CancellationToken ct)
    {
        var snapshot = state.Current;
        var reviews = snapshot.Reviews.ToLookup(r => (r.RepositoryId, r.Fingerprint, r.Id));
        var authors = snapshot.Published.SelectMany(p => reviews[(p.RepositoryId, p.Fingerprint, p.Plugin.Id)])
            .Select(r => r.Author).Distinct().ToArray();
        var names = authors.Length == 0 ? new Dictionary<Guid,string>() :
            await db.UserAccounts.AsNoTracking().Where(a => authors.Contains(a.ID)).ToDictionaryAsync(a => a.ID, a => a.Nickname, ct);
        var items = snapshot.Published.Select(p => new
        {
            p.RepositoryId, p.Repository, p.Fingerprint, p.Plugin.Id, p.Plugin.Name, p.Plugin.Description,
            p.Plugin.Version, p.Plugin.Tags, featured = p.Reason.Length > 0, p.Reason,
            reviews = reviews[(p.RepositoryId, p.Fingerprint, p.Plugin.Id)].Where(r => names.ContainsKey(r.Author))
                .Select(r => new { nickname = names[r.Author], r.Recommended, r.Comment, mine = user.UserId == r.Author }).ToArray()
        }).OrderByDescending(p => p.featured).ThenByDescending(p => p.reviews.Count(r => r.Recommended))
            .ThenBy(p => p.Name, StringComparer.Ordinal).ToArray();
        return new { signedIn = user.IsAuthenticated, canManage = await admin.IsAdministratorAsync(ct), items };
    }

    private async Task<IResult> ReviewAsync(Feedback input, bool withdraw, CancellationToken ct)
    {
        if (user.UserId is not Guid author) return Results.Unauthorized();
        if (!withdraw && input.Recommended == null) return Results.Problem(statusCode: 400, detail: "请选择是否推荐。");
        await state.Writer.WaitAsync(ct);
        try
        {
            var snapshot = state.Current;
            var item = snapshot.Published.SingleOrDefault(p => p.RepositoryId == input.RepositoryId && p.Plugin.Id == input.Id);
            if (item == null) return Results.Problem(statusCode: 404, detail: "该插件未公开或已下架。");
            var reviews = snapshot.Reviews.Where(r => r.RepositoryId != item.RepositoryId || r.Fingerprint != item.Fingerprint ||
                r.Id != item.Plugin.Id || r.Author != author).ToList();
            if (!withdraw) reviews.Add(new(item.RepositoryId, item.Fingerprint, item.Plugin.Id, author,
                input.Recommended!.Value, input.Comment?.Trim() ?? ""));
            state.Save(snapshot with { Reviews = reviews.ToArray() });
        }
        finally { state.Writer.Release(); }
        return Results.Ok(await BrowseAsync(ct));
    }
}

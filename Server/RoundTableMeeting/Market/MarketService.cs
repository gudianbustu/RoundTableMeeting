using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Scenes;
using static RoundTableMeeting.Market.MarketState;

namespace RoundTableMeeting.Market;

/// <summary>处理站点市场的查询、来源管理和已授权的版本操作。</summary>
/// <param name="state">站点持久状态。</param>
/// <param name="catalog">运行中的场景。</param>
/// <param name="impact">房间和消息依赖检查。</param>
/// <param name="admin">当前账号的实时授权。</param>
/// <param name="github">公开仓库服务。</param>
/// <param name="startup">冷启动与在线生效共用的文件事务。</param>
/// <param name="logger">运行日志。</param>
internal sealed class MarketService(MarketState state, SceneCatalog catalog, MarketImpact impact,
    IAdministratorAccessService admin, GitHubMarket github, MarketStartup startup, ILogger<MarketService> logger)
{
    private static object Describe(MarketSource source) => new
    {
        source.RepositoryId, source.Repository, source.Name, source.Description, source.Plugins
    };

    internal async Task<object> ViewAsync(CancellationToken ct)
    {
        using var reading = await catalog.Traffic.EnterAsync(ct);
        var canManage = await admin.IsAdministratorAsync(ct);
        var current = state.Current;
        var counts = canManage ? await impact.ReadAsync(ct) : [];
        var owners = current.Bindings.Where(b => b.Installed).ToDictionary(b => b.Id);
        var confirmations = new Dictionary<string, string>();
        if (canManage)
            foreach (var binding in current.Bindings)
                try { confirmations[binding.Id] = await impact.Replacement.InspectAsync(binding, ct); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                { logger.LogWarning(ex, "插件 {Id} 无法核实归属或发件箱，不提供换源", binding.Id); }
        var issues = current.Issues.ToList();
        if (state.Faulted) issues.Add(new("market", "市场恢复失败，请核查服务端日志。"));
        var installed = catalog.Entries.Keys.Union(owners.Keys).Union(catalog.Failures.Keys).Order().Select(id =>
        {
            var binding = owners.GetValueOrDefault(id);
            var entry = catalog.Entries.GetValueOrDefault(id);
            var usage = counts.GetValueOrDefault(id);
            var eventCount = usage?.EventCount ?? 0;
            if (canManage && entry != null)
            {
                try { eventCount += MarketImpact.Outbox(entry.Extension); }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "插件 {Id} 发件箱读取失败", id);
                    issues.Add(new(id, "无法核实插件发件箱，请先检查插件。"));
                }
            }
            if (entry == null) issues.Add(new(id, catalog.Failures.GetValueOrDefault(id) ?? "未找到已安装的扩展目录。"));
            return new
            {
                id, name = entry?.Name ?? binding?.Name ?? id, version = entry?.Version ?? binding?.Version ?? "",
                tags = entry?.Tags ?? [], repositoryId = binding?.RepositoryId, repository = binding?.Repository,
                instance = canManage ? binding?.Instance : null,
                roomCount = usage?.RoomCount ?? 0, eventCount, loaded = entry != null
            };
        }).ToArray();
        return new
        {
            platform = Platform, sdkVersion = SdkVersion, canManage, sources = current.Sources.Select(Describe), installed,
            pending = current.Plans.Select(p => new { p.Id, p.Plugin.Name, p.Plugin.Version, p.RepositoryId, p.Repository, p.Operation,
                p.Sha256, ticket = canManage ? p.Ticket : (Guid?)null }),
            reservations = current.Bindings.Select(b => new { b.Id, b.RepositoryId, b.Repository, b.Version,
                impact = confirmations.GetValueOrDefault(b.Id) }),
            published = current.Published.Select(p => new { p.RepositoryId, p.Plugin.Id, p.Plugin.Version, p.Reason }),
            issues = canManage ? issues.ToArray() : []
        };
    }

    internal async Task<object> ExecuteAsync(string action, MarketEndpoints.Command input, CancellationToken ct)
    {
        if (action == "preview") return Describe(await github.ReadAsync(input.Repository ?? "", ct));
        await state.Writer.WaitAsync(ct);
        try
        {
            if (state.Faulted) throw new InvalidDataException("市场不可写，请检查服务端日志。");
            var current = state.Current;
            var source = current.Sources.SingleOrDefault(s => s.RepositoryId == input.RepositoryId);
            var id = input.Id ?? "";
            if (action is "cancel" or "apply")
            {
                var approved = current.Plans.SingleOrDefault(p => p.Id == id && p.Ticket == input.Ticket)
                    ?? throw new InvalidDataException("操作计划已变化，请刷新后再确认。");
                if (action == "apply")
                {
                    if (!await admin.IsAdministratorAsync(ct)) return Results.Forbid();
                    await startup.ApplyNowAsync(approved, ct);
                    DeletePackage(approved.Ticket);
                    return await ViewAsync(ct);
                }
            }
            var ticket = Guid.NewGuid();
            try
            {
                var next = action switch
                {
                    "subscribe" or "refresh" => await UpdateSourceAsync(current, input, source, action == "refresh", ct),
                    "remove" => RemoveSource(current, Required(source)),
                    "publish" or "unpublish" => CommunityDirectory.Publish(current, Required(source), input, action == "publish"),
                    "stage" or "replace" => await StageAsync(current, Required(source), input, ticket, action == "replace", ct),
                    "uninstall" => await UninstallAsync(current, id, input, ticket, ct),
                    "cancel" => Cancel(current, id),
                    _ => throw new InvalidDataException("未知的市场操作。")
                };
                if (!await admin.IsAdministratorAsync(ct)) return Results.Forbid();
                ct.ThrowIfCancellationRequested();
                state.Save(next);
            }
            finally
            {
                if (action is "stage" or "replace" && !state.Current.Plans.Any(p => p.Ticket == ticket)) DeletePackage(ticket);
            }
            if (action == "cancel") DeletePackage(current.Plans.Single(p => p.Id == id).Ticket);
        }
        finally { state.Writer.Release(); }
        return await ViewAsync(ct);
    }

    private void DeletePackage(Guid ticket)
    {
        try { File.Delete(state.Package(ticket)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { logger.LogWarning(ex, "待清理的暂存包将在重启时重新处理"); }
    }

    private static MarketSource Required(MarketSource? source) =>
        source ?? throw new InvalidDataException("未订阅此仓库，请刷新市场。");

    private async Task<Snapshot> UpdateSourceAsync(Snapshot current, MarketEndpoints.Command input, MarketSource? source,
        bool refresh, CancellationToken ct)
    {
        if (!refresh && source != null) throw new InvalidDataException("该仓库已经订阅。");
        var latest = await github.ReadAsync(refresh ? Required(source).Repository : input.Repository ?? "", ct);
        if (latest.RepositoryId != input.RepositoryId)
            throw new InvalidDataException("仓库身份已变化，请重新预览。");
        if (source != null && latest.Plugins.Any(p => source.Plugins.Any(old => old.Id == p.Id &&
            old.Version == p.Version && old.Packages.Any(a => p.Packages.Any(b => b.Platform == a.Platform && b.Sha256 != a.Sha256)))))
            throw new InvalidDataException("拒绝同一版本替换安装包。");
        if (current.Sources.Any(s => s.RepositoryId != latest.RepositoryId &&
            s.Repository.Equals(latest.Repository, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("此地址已关联到其他仓库，请先核实来源。");
        return current with { Sources = [.. current.Sources.Where(s => s.RepositoryId != latest.RepositoryId), latest] };
    }

    private static Snapshot RemoveSource(Snapshot current, MarketSource source)
    {
        if (current.Plans.Any(p => p.RepositoryId == source.RepositoryId || p.Previous?.RepositoryId == source.RepositoryId))
            throw new InvalidDataException("请先撤销该来源的待生效操作，或重启使其生效。");
        return current with
        {
            Sources = current.Sources.Where(s => s.RepositoryId != source.RepositoryId).ToArray(),
            Published = current.Published.Where(p => p.RepositoryId != source.RepositoryId).ToArray()
        };
    }

    private static Snapshot Queue(Snapshot current, Plan plan)
    {
        if (current.Plans.Any(p => p.Id == plan.Id))
            throw new InvalidDataException("该插件已有待生效操作，请刷新市场。");
        return current with
        {
            Plans = [.. current.Plans, plan],
            Issues = current.Issues.Where(i => i.Id != plan.Id).ToArray()
        };
    }

    private async Task<Snapshot> StageAsync(Snapshot current, MarketSource source, MarketEndpoints.Command input,
        Guid ticket, bool replace, CancellationToken ct)
    {
        var plugin = source.Plugins.SingleOrDefault(p => p.Id == input.Id && p.Version == input.Version)
            ?? throw new InvalidDataException("目录中的版本已变化，请重新确认。");
        var package = plugin.Packages.SingleOrDefault(p => p.Platform == Platform && p.Sha256 == input.Sha256);
        if (package == null || plugin.SdkVersion != SdkVersion)
            throw new InvalidDataException("平台、SDK 或安装包摘要不匹配。");
        package.Verify(plugin);
        var id = plugin.Id;
        var owner = current.Bindings.SingleOrDefault(b => b.Id == id);
        if (replace != (owner != null && owner.RepositoryId != source.RepositoryId))
            throw new InvalidDataException("来源归属与操作不符，异源插件须单独确认换源。");
        if (replace && input.Impact != await impact.Replacement.InspectAsync(owner!, ct))
            throw new InvalidDataException("换源影响已变化，请刷新后重新确认。");
        var updating = owner?.Installed == true;
        if (!updating && (catalog.Entries.ContainsKey(id) || Directory.Exists(Path.Combine(catalog.Root, id))))
            throw new InvalidDataException("已存在同标识的本地扩展，无法覆盖。");
        if (updating && (!catalog.Entries.TryGetValue(id, out var entry) || entry.Version != owner!.Version))
            throw new InvalidDataException("当前插件未加载或版本发生变化，请先核实本地文件。");
        if (owner != null && !replace)
        {
            var comparison = Version.Parse(plugin.Version).CompareTo(Version.Parse(owner.Version));
            if (comparison < 0 || (comparison == 0 && (updating || package.Sha256 != owner.Sha256)))
                throw new InvalidDataException("拒绝降级、重复更新或同版本更换安装包。");
        }
        var next = Queue(current, new(id, source.RepositoryId, source.Repository, replace ? "replace" : updating ? "update" : "install",
            plugin, Platform, package.Sha256, replace ? ticket : owner?.Instance ?? ticket, ticket,
            Previous: owner, Impact: replace ? input.Impact : null,
            Outbox: replace ? impact.Replacement.Outbox(owner!) : null));
        var zip = state.Package(ticket);
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        await github.DownloadAsync(source, plugin, package, zip, ct);
        state.Files.Validate(zip, plugin);
        return next;
    }

    private async Task<Snapshot> UninstallAsync(Snapshot current, string id, MarketEndpoints.Command input, Guid ticket, CancellationToken ct)
    {
        var owner = current.Bindings.SingleOrDefault(b => b.Id == id && b.Installed && b.Version == input.Version &&
            b.RepositoryId == input.RepositoryId && b.Instance == input.Instance)
            ?? throw new InvalidDataException("卸载目标的来源、安装实例或版本已变化，请刷新后重新确认。");
        if (!catalog.Entries.TryGetValue(id, out var entry) || entry.Version != owner.Version)
            throw new InvalidDataException("无法确认原插件运行状态，请先核实本地文件。");
        await impact.RequireFreeAsync(id, ct);
        var plugin = new MarketPlugin(id, owner.Name, "", owner.Version, entry.Tags, SdkVersion, "", []);
        return Queue(current, new(id, owner.RepositoryId, owner.Repository, "uninstall", plugin, Platform, owner.Sha256, owner.Instance, ticket, Previous: owner));
    }

    private static Snapshot Cancel(Snapshot current, string id)
    {
        if (!current.Plans.Any(p => p.Id == id)) throw new InvalidDataException("没有可撤销的待生效操作。");
        return current with { Plans = current.Plans.Where(p => p.Id != id).ToArray() };
    }
}

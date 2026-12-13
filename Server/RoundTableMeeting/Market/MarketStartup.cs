using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RoundTableMeeting.Domain.Enums;
using RoundTableMeeting.RealtimeChat;
using RoundTableMeeting.Repository.Sqlite.Database;
using RoundTableMeeting.Scenes;
using static RoundTableMeeting.Market.MarketState;

namespace RoundTableMeeting.Market;

/// <summary>在房间和后台投递启动前完成文件事务，仅初始化通过的版本供本次运行使用。</summary>
/// <param name="state">站点持久状态。</param>
/// <param name="catalog">本次启动的场景目录。</param>
/// <param name="impact">卸载依赖检查。</param>
/// <param name="db">房间成员信息。</param>
/// <param name="directory">通知用户刷新可用场景。</param>
/// <param name="logger">安装日志。</param>
internal sealed class MarketStartup(MarketState state, SceneCatalog catalog, MarketImpact impact,
    RoundTableMeetingDbContext db, IHubContext<RoomDirectoryHub> directory, ILogger<MarketStartup> logger)
{
    internal async Task ApplyNowAsync(Plan plan, CancellationToken ct)
    {
        var handled = new HashSet<string>(StringComparer.Ordinal);
        using (await catalog.Traffic.PauseAsync(ct))
        {
            var id = plan.Id;
            if (plan.Operation == "uninstall") await impact.RequireFreeAsync(id, ct);
            if (plan.Operation != "install" && catalog.Entries.TryRemove(id, out var previous))
                previous.Extension.Dispose();
            try
            {
                await ApplyAsync(plan with { Drained = true }, handled);
                if (!handled.Contains(id) && state.Current.Bindings.Any(b => b.Id == id && b.Installed))
                    catalog.LoadDirectory(Path.Combine(catalog.Root, id), managed: true);
            }
            catch (Exception ex)
            {
                state.Faulted = true;
                logger.LogError(ex, "插件 {Id} 热切换恢复失败，请检查服务端文件后重启", id);
                throw new InvalidDataException("切换未完成，已停止写入市场，请检查服务端日志。");
            }
            finally { catalog.Changed.Notify(); }
        }

        // 只向每个成员发送其所在的房间标识，版本变化不改变房间当前场景代次。
        try
        {
            var participants = await db.MeetingParticipants.AsNoTracking()
                .Where(m => m.ParticipantType == ParticipantType.Human && m.UserId.HasValue &&
                    m.MembershipState == MeetingMembershipState.Joined &&
                    db.Meetings.Any(room => room.ID == m.MeetingId && room.LifecycleState == MeetingLifecycleState.Active))
                .Select(m => new { m.MeetingId, m.UserId }).ToListAsync(CancellationToken.None);
            foreach (var room in participants.GroupBy(m => m.MeetingId))
                await directory.Clients.Groups(room.Select(m => RoomDirectoryHub.AccountGroup(m.UserId!.Value)).ToArray())
                    .SendAsync("roomSceneChanged", room.Key, CancellationToken.None);
        }
        catch (Exception ex) { logger.LogWarning(ex, "场景已切换，但房间列表推送失败"); }
    }

    internal async Task StartAsync(IHostApplicationLifetime lifetime)
    {
        var handled = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (!state.Faulted)
            {
                state.Files.Recover(id => state.Current.Committed == id);
                if (state.Current.Committed != null) state.Save(state.Current with { Committed = null });
                foreach (var plan in state.Current.Plans)
                    await ApplyAsync(plan, handled);
                CleanPackages();
            }
        }
        catch (Exception ex)
        {
            state.Faulted = true;
            logger.LogError(ex, "恢复市场文件事务失败，禁止进一步写入");
        }

        // 未完成回滚的候选目录绝不能作为独立插件绕过校验。
        var transactions = Path.Combine(state.Root, "transactions");
        if (Directory.Exists(transactions))
            foreach (var dir in Directory.GetDirectories(transactions)) handled.Add(Path.GetFileName(dir));
        catalog.Scan(handled, state.Current.Bindings.Where(b => b.Installed).Select(b => b.Id).ToHashSet());
        lifetime.ApplicationStopped.Register(() => MarkDrained(state, catalog, logger));
    }

    private async Task ApplyAsync(Plan plan, HashSet<string> handled)
    {
        var snapshot = state.Current;
        var id = plan.Id;
        var next = snapshot with
        {
            Plans = snapshot.Plans.Where(p => p.Id != id).ToArray(),
            Issues = snapshot.Issues.Where(i => i.Id != id).ToArray()
        };
        var uninstall = plan.Operation == "uninstall";
        var plugin = plan.Plugin;
        var live = Path.Combine(catalog.Root, id);
        var applied = false;
        try
        {
            if (!MarketManifest.IsId(id) || plugin.Id != id)
                throw new InvalidDataException("安装计划中的插件标识无效。");
            var owner = snapshot.Bindings.SingleOrDefault(b => b.Id == id);
            if (owner != null && (owner.RepositoryId != plan.RepositoryId || owner.Fingerprint != plan.Fingerprint))
                throw new InvalidDataException("已安装插件的来源已改变。");
            if (plan.Operation == "install")
            {
                if (owner?.Installed == true || Directory.Exists(live) || catalog.Entries.ContainsKey(id))
                    throw new InvalidDataException("安装目录已被占用，未覆盖本地插件。");
            }
            else
            {
                if (owner?.Installed != true || !Directory.Exists(live))
                    throw new InvalidDataException("原插件已移除，请重新检查站点。");
                using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(live, "extension.json")));
                if (doc.RootElement.GetProperty("id").GetString() != id ||
                    doc.RootElement.GetProperty("version").GetString() != owner.Version)
                    throw new InvalidDataException("本地插件版本已改变，请重新确认操作。");
            }
            if (uninstall)
            {
                if (!plan.Drained) throw new InvalidDataException("停机时未能确认插件发件箱已清空，请检查后重新安排卸载。");
                await impact.RequireFreeAsync(id, CancellationToken.None);
                state.Files.Apply(id, null, null);
                applied = true;
            }
            else
            {
                if (plan.Platform != Platform || plugin.SdkVersion != SdkVersion)
                    throw new InvalidDataException("重启后的站点平台或 SDK 已改变，请重新选择版本。");
                var package = plugin.Packages.Single(p => p.Platform == Platform);
                package.Verify(plugin);
                if (package.Fingerprint != plan.Fingerprint || package.Sha256 != plan.Sha256)
                    throw new InvalidDataException("签名与已确认的发布者或安装包不一致。");
                var zip = state.Package(plan.Ticket);
                await using (var file = File.OpenRead(zip))
                {
                    var hash = await SHA256.HashDataAsync(file);
                    if (!Convert.ToHexStringLower(hash).Equals(plan.Sha256, StringComparison.Ordinal))
                        throw new InvalidDataException("暂存安装包的 SHA-256 校验失败。");
                }
                state.Files.Apply(id, zip, plugin);
                applied = true;
                File.WriteAllText(Path.Combine(live, ".market-managed"), plan.Sha256);
                catalog.LoadDirectory(live, managed: true);
                if (!catalog.Entries.ContainsKey(id)) throw new InvalidDataException(catalog.Failures[id]);
                handled.Add(id);
            }
            var binding = new Binding(id, plan.RepositoryId, plan.Repository, plugin.Name, plugin.Version, plan.Sha256, plan.Fingerprint, !uninstall);
            state.Save(next with { Bindings = [.. next.Bindings.Where(b => b.Id != id), binding], Committed = id });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "扩展 {Id} 的 {Operation} 计划执行失败", id, plan.Operation);
            if (applied)
            {
                if (catalog.Entries.TryRemove(id, out var entry)) entry.Extension.Dispose();
                state.Files.Rollback(id);
                handled.Remove(id);
                catalog.Failures.TryRemove(id, out _);
            }
            var reason = ex is InvalidDataException ? ex.Message : "执行安装计划失败，请检查文件权限、暂存包及服务端日志。";
            state.Save(next with { Issues = [.. next.Issues, new(id, reason)] });
            return;
        }

        // 此后若中断，下一次启动只需补做备份归档，不能再回滚已提交版本。
        state.Files.Commit(id);
        state.Save(state.Current with { Committed = null });
    }

    private void CleanPackages()
    {
        var directory = Path.Combine(state.Root, "packages");
        if (!Directory.Exists(directory)) return;
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _) || !file.EndsWith(".zip", StringComparison.Ordinal)) continue;
            try { File.Delete(file); }
            catch (IOException ex) { logger.LogWarning(ex, "无法清理已处理的安装包"); }
        }
    }

    private static void MarkDrained(MarketState state, SceneCatalog catalog, ILogger logger)
    {
        if (state.Faulted || !state.Current.Plans.Any(p => p.Operation == "uninstall")) return;
        try
        {
            var plans = state.Current.Plans.Select(p =>
                p.Operation == "uninstall" && catalog.Entries.TryGetValue(p.Id, out var entry) &&
                MarketImpact.Outbox(entry.Extension) == 0 ? p with { Drained = true } : p).ToArray();
            state.Save(state.Current with { Plans = plans });
        }
        catch (Exception ex) { logger.LogWarning(ex, "无法确认插件发件箱状态，保留原插件"); }
    }
}

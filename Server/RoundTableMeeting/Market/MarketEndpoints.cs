using RoundTableMeeting.Authentication;

namespace RoundTableMeeting.Market;

/// <summary>注册站点场景市场的浏览和管理接口。</summary>
internal static class MarketEndpoints
{
    internal sealed record Command(string? Repository, long? RepositoryId, string? Id, string? Version, string? Sha256,
        string? Impact, Guid? Ticket, string? Reason, Guid? Instance);

    internal static void AddMarket(this IServiceCollection services)
    {
        services.AddHttpClient<GitHubMarket>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();
        services.AddSingleton(sp => new MarketState(sp.GetRequiredService<Scenes.SceneCatalog>(), sp.GetRequiredService<ILogger<MarketState>>()));
        services.AddScoped<MarketImpact>();
        services.AddScoped<MarketStartup>();
        services.AddScoped<MarketService>();
        services.AddScoped<CommunityDirectory>();
    }

    internal static void MapMarket(this WebApplication app)
    {
        var group = app.MapGroup("/api/market").RequireAuthorization().WithMetadata(new NoStoreResponseAttribute());
        group.MapGet("", (MarketService market, CancellationToken ct) => market.ViewAsync(ct))
            .WithMetadata(new RequireBrowserOriginAttribute(allowMissingOriginForGet: true));
        CommunityDirectory.MapRoutes(app);
        foreach (var operation in new[] { "preview", "subscribe", "refresh", "remove", "stage", "replace", "uninstall", "cancel", "apply", "publish", "unpublish" })
        {
            group.MapPost("/" + operation, async (MarketService market, Command command, CancellationToken ct) =>
            {
                try
                {
                    var response = await market.ExecuteAsync(operation, command, ct);
                    return response as IResult ?? Results.Ok(response);
                }
                catch (InvalidDataException error) { return Results.Problem(statusCode: 400, detail: error.Message); }
                catch (HttpRequestException) { return Results.Problem(statusCode: 502, detail: "无法从 GitHub 读取该仓库或发布包，请稍后重试。"); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                { return Results.Problem(statusCode: 502, detail: "访问 GitHub 超时，请重试。"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { return Results.Problem(statusCode: 500, detail: "无法写入站点插件目录，请检查磁盘及文件权限。"); }
            }).RequireAuthorization("AdminOnly").WithMetadata(new RequireBrowserOriginAttribute(requireJsonBody: true));
        }
    }
}

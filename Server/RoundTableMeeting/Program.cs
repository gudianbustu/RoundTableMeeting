using RoundTableMeeting.Scenes;
using RoundTableMeeting.Market;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using RoundTableMeeting.Abstraction.Persistence;
using RoundTableMeeting.Hosting;
using RoundTableMeeting.Abstraction.Services;
using RoundTableMeeting.Abstraction.Contracts.Authentication;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Authentication;
using RoundTableMeeting.OpenApi;
using RoundTableMeeting.RealtimeChat;
using Serilog;
using Serilog.Context;

if (args.FirstOrDefault() == "--scene-worker")
{
    Environment.ExitCode = RoundTableMeeting.Market.Worker.SceneWorker.Run(args);
    return;
}

Activity.DefaultIdFormat = ActivityIdFormat.W3C;
Activity.ForceDefaultIdFormat = true;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Services.AddResponseCompression(options =>
    {
        options.EnableForHttps = true;
        options.MimeTypes = ["text/javascript", "application/octet-stream"];
    });
    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.With<RoundTableMeeting.Errors.RequestLogPropertyEnricher>()
        .Enrich.FromLogContext());

    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        });
    builder.Services.AddOpenApi(options =>
    {
        options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
        options.AddOperationTransformer<MeetingOpenApiOperationTransformer>();
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Servers = null;
            return Task.CompletedTask;
        });
    });
    builder.AddRoundTableMeetingServices();
    builder.Services.AddMemoryCache();
    builder.Services.AddSingleton<RoundTableMeeting.AgentCollaboration.AgentInvitationLinks>();
    builder.Services.AddSingleton<RoundTableMeeting.Avatars.PublicAvatarLibrary>();

    builder.Services.AddSingleton<RoundTableMeeting.Application.Avatars.IPublicAvatarCatalog>(sp =>
        sp.GetRequiredService<RoundTableMeeting.Avatars.PublicAvatarLibrary>());

    builder.Services.AddSingleton(sp => new SceneCatalog(Path.Combine(AppContext.BaseDirectory, "extensions"), sp.GetRequiredService<ILogger<SceneCatalog>>(),
        Path.GetFullPath(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(builder.Configuration["Database:ConnectionString"]).DataSource, AppContext.BaseDirectory) + ".chat"));
    builder.Services.AddMarket();
    builder.Services.AddSingleton<SceneRoomChanges>();
    builder.Services.AddSingleton<RoundTableMeeting.Domain.Repositories.IRoomChangeListener>(sp => sp.GetRequiredService<SceneRoomChanges>());
    builder.Services.AddHostedService(sp => sp.GetRequiredService<SceneRoomChanges>());
    builder.Services.AddScoped<SceneLifecycle>();
    builder.Services.AddScoped<RoundTableMeeting.Domain.Repositories.IRoomChangeWriter>(sp => sp.GetRequiredService<SceneLifecycle>());
    builder.Services.AddScoped<SceneContextFactory>();
    builder.Services.AddScoped<SceneRuntime>();
    builder.Services.AddSingleton<HarnessPresence>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<HarnessPresence>());
    builder.Services.AddSingleton<SceneRosterNotifications>();
    builder.Services.AddSingleton<MeetingProgress>();
    builder.Services.AddScoped<SceneActivities>();
    builder.Services.AddScoped<SceneInbox>();
    builder.Services.AddScoped<RoundTableMeeting.Abstraction.Services.IInitialRoomSceneService>(sp => sp.GetRequiredService<SceneLifecycle>());
    builder.Services.AddHostedService<SceneOutboxWorker>();
    var app = builder.Build();
    // 在接受请求前完成迁移和幂等账号播种
    using (var scope = app.Services.CreateScope())
    {
        await scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
        await scope.ServiceProvider.GetRequiredService<MarketStartup>().StartAsync(app.Lifetime);
        await scope.ServiceProvider.GetRequiredService<RoundTableMeeting.Avatars.PublicAvatarLibrary>().InitializeAsync();
        var authenticationOptions = scope.ServiceProvider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;
        await scope.ServiceProvider.GetRequiredService<IAccountSeeder>().SeedAsync(
            authenticationOptions.SeedAccounts.Select(account => new SeedAccountInput(account.Username!, account.Nickname!, account.Password!)).ToArray(),
            initialAdminUsername: authenticationOptions.InitialAdminUsername);
    }

    app.Use(async (context, next) =>
    {
        using (LogContext.PushProperty("traceId", RoundTableMeeting.Errors.TraceIdResolver.Resolve(context)))
        {
            await next();
        }
    });
    app.UseExceptionHandler();
    app.UseSerilogRequestLogging(options =>
    {
        options.GetLevel = (_, _, _) => Serilog.Events.LogEventLevel.Information;
        options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
        {
            diagnosticContext.Set("traceId", RoundTableMeeting.Errors.TraceIdResolver.Resolve(httpContext));
            diagnosticContext.Set("requestMethod", httpContext.Request.Method);
            diagnosticContext.Set("requestPath", httpContext.Request.Path.Value ?? string.Empty);
        };
    });
    app.UseHttpsRedirection();
    app.UseRouting();
    app.UseWhen(context => context.GetEndpoint()?.Metadata.GetMetadata<SceneScriptResponse>() is not null,
        branch => branch.UseResponseCompression());
    app.UseDefaultFiles();
    app.UseMiddleware<PrecompressedAssetMiddleware>();
    app.UseStaticFiles();
    app.UseMiddleware<SensitiveResponseHeadersMiddleware>();
    app.UseMiddleware<OriginValidationMiddleware>();
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseMiddleware<McpPostKeepAliveMiddleware>();
    app.MapOpenApi().AllowAnonymous();
    app.MapGet(RoundTableMeeting.AgentCollaboration.NativeMeetingGuide.Path, () => Results.Text(RoundTableMeeting.AgentCollaboration.NativeMeetingGuide.Text, "text/plain; charset=utf-8")).AllowAnonymous();
    app.MapControllers();
    app.MapScenes();
    app.MapMarket();
    app.MapMcp("/mcp").AllowAnonymous();
    app.MapHub<RoomDirectoryHub>("/hubs/room-directory", options => options.CloseOnAuthenticationExpiration = true)
        .RequireAuthorization()
        .WithMetadata(new RequireBrowserOriginAttribute(allowMissingOriginForGet: true), new NoStoreResponseAttribute());
    app.Map("/api/{**path}", async (HttpContext context) =>
    {
        await RoundTableMeeting.Errors.ApiProblemDetailsWriter.WriteAsync(context, StatusCodes.Status404NotFound, "route_not_found");
    }).AllowAnonymous();
    app.MapScalarApiReference("/scalar/v1", options => options.WithOpenApiRoutePattern("/openapi/v1.json")).AllowAnonymous();
    // 仅对浏览器页面请求提供 SPA，API 和文档路径保持真实的 404 响应
    app.MapFallback(async context =>
    {
        var acceptsHtml = context.Request.GetTypedHeaders().Accept?.Any(value =>
            value.MediaType.HasValue && value.MediaType.Value.Equals("text/html", StringComparison.OrdinalIgnoreCase)) == true;
        var isPageRequest = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
        var excluded = context.Request.Path.StartsWithSegments("/api")
            || context.Request.Path.StartsWithSegments("/openapi")
            || context.Request.Path.StartsWithSegments("/scalar")
            || context.Request.Path.StartsWithSegments("/hubs")
            || context.Request.Path.StartsWithSegments("/mcp");
        if (!isPageRequest || !acceptsHtml || excluded)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var webRootPath = app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
        var indexPath = Path.Combine(webRootPath, "index.html");
        if (!File.Exists(indexPath))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await context.Response.SendFileAsync(indexPath);
    }).AllowAnonymous();
    app.Run();
}
catch (Exception exception)
{
    Log.Fatal(
        "Application terminated unexpectedly. ExceptionType: {ExceptionType}",
        exception.GetType().FullName ?? exception.GetType().Name);
    Environment.ExitCode = 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

/// <summary>
/// 提供应用或实验的顶层启动入口
/// </summary>
public partial class Program;

using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using RoundTableMeeting.Authentication;

[assembly: HostingStartup(typeof(RoundTableMeeting.Development.DevIdentity))]

namespace RoundTableMeeting.Development;

/// <summary>仅编入开发者工具的宿主。每个临时站点的凭证随其目录创建和清理。</summary>
public sealed class DevIdentity : IHostingStartup
{
    /// <inheritdoc/>
    public void Configure(IWebHostBuilder builder)
    {
        var root = AppContext.BaseDirectory;
        // 浏览器的 Cookie 不按端口隔离。同一临时站点重启后仍需要验证原来的 Cookie 和 Agent 句柄。
        var identity = "RoundTableMeeting.Dev." + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(root)));
        builder.ConfigureServices(services =>
        {
            services.AddDataProtection()
                .SetApplicationName(identity)
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(root, ".dev-keys")));
            services.PostConfigure<CookieAuthenticationOptions>(AuthenticationConstants.Scheme,
                options => options.Cookie.Name = identity);
        });
    }
}

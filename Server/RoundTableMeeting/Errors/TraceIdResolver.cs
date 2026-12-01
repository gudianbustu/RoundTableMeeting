using System.Diagnostics;

namespace RoundTableMeeting.Errors;

/// <summary>
/// 解析日志和错误响应使用的追踪标识
/// </summary>
public static class TraceIdResolver
{
    /// <summary>
    /// 解析当前请求的追踪标识
    /// </summary>
    /// <param name="httpContext">当前 HTTP 请求上下文。</param>
    /// <returns>解析调用所需的值后返回的文本。</returns>
    public static string Resolve(HttpContext httpContext)
        => Activity.Current?.TraceId.ToString() ?? httpContext.TraceIdentifier;
}

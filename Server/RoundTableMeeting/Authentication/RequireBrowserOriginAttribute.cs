namespace RoundTableMeeting.Authentication;

/// <summary>
/// 标记需要浏览器来源校验的端点
/// </summary>
/// <param name="requireJsonBody">是否要求请求正文采用 JSON 格式。</param>
/// <param name="allowMissingOriginForGet">是否允许 GET 请求省略 Origin 请求头。</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class RequireBrowserOriginAttribute(bool requireJsonBody = false, bool allowMissingOriginForGet = false) : Attribute
{
    /// <summary>
    /// 端点是否必须接收 application/json 请求体
    /// </summary>
    public bool RequireJsonBody { get; } = requireJsonBody;

    /// <summary>
    /// 是否允许浏览器同源 GET 传输在不发送 Origin 头时继续。
    /// </summary>
    public bool AllowMissingOriginForGet { get; } = allowMissingOriginForGet;
}

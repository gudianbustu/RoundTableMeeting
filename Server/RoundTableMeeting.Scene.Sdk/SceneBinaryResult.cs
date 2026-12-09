namespace RoundTableMeeting.Scene.Sdk;

/// <summary>响应状态和内容。可定位的成功读取流支持范围请求。</summary>
/// <param name="Status">状态码。</param>
/// <param name="Body">响应流。</param>
/// <param name="ContentType">媒体类型。</param>
/// <param name="DownloadName">建议下载名称。</param>
public sealed record SceneBinaryResult(int Status, Stream? Body = null, string ContentType = "application/octet-stream", string? DownloadName = null);

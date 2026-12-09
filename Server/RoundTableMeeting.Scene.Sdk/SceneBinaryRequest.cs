namespace RoundTableMeeting.Scene.Sdk;

/// <summary>请求方法、扩展参数、媒体类型和原始输入流。</summary>
/// <param name="Method">请求方法。</param>
/// <param name="Parameters">查询参数。</param>
/// <param name="ContentType">媒体类型。</param>
/// <param name="Body">请求流。</param>
public sealed record SceneBinaryRequest(string Method, IReadOnlyDictionary<string,string> Parameters, string? ContentType, Stream Body);

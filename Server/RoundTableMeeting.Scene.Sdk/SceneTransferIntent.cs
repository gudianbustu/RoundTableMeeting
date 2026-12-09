namespace RoundTableMeeting.Scene.Sdk;

/// <summary>扩展从 Agent 动作返回此值，请求宿主签发绑定当前会话的二进制传输票据。</summary>
/// <param name="Method">传输方法，限 GET 或 POST。</param>
/// <param name="Operation">扩展的二进制操作。</param>
/// <param name="Parameters">由扩展固定的操作参数。</param>
public sealed record SceneTransferIntent(string Method, string Operation, IReadOnlyDictionary<string,string> Parameters);

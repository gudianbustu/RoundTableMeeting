namespace RoundTableMeeting.Scene.Sdk;

/// <summary>在已验证的成员上下文中传输二进制内容。</summary>
public interface ISceneBinaryExtension
{
    /// <summary>请求流仅在调用期间有效；响应流由宿主释放。</summary>
    /// <param name="context">房间成员上下文。</param>
    /// <param name="operation">扩展定义的操作名。</param>
    /// <param name="request">二进制请求。</param>
    /// <param name="commit">流读取完毕后调用。宿主在原成员和场景代次有效时执行同步短提交。</param>
    /// <param name="cancellationToken">请求取消令牌。</param>
    /// <returns>扩展产生的响应。</returns>
    Task<SceneBinaryResult> TransferAsync(SceneContext context, string operation, SceneBinaryRequest request, Func<Action, Task> commit, CancellationToken cancellationToken);
}

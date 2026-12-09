using System.Text.Json;

namespace RoundTableMeeting.Scene.Sdk;

/// <summary>安装的场景扩展，由宿主按清单加载。</summary>
public interface ISceneExtension : IDisposable
{
    /// <summary>初始化扩展数据库和运行期资源。</summary>
    /// <param name="root">清单所在的绝对目录。</param>
    void Initialize(string root);
    /// <summary>公开给当前场景成员的工具。</summary>
    IReadOnlyList<SceneTool> Tools { get; }
    /// <summary>处理已绑定到当前房间的业务请求。</summary>
    /// <param name="context">宿主核验后的房间身份。</param>
    /// <param name="action">扩展路由或工具名称。</param>
    /// <param name="input">动作参数。</param>
    /// <returns>可序列化的业务结果。</returns>
    object Invoke(SceneContext context, string action, JsonElement input);
    /// <summary>一次性接收生命周期通知。</summary>
    /// <param name="notice">场景和成员变化。</param>
    void Notify(SceneNotice notice);
    /// <summary>读取等待宿主确认的定向事件。</summary>
    /// <returns>稳定标识的待交接事件。</returns>
    IReadOnlyList<SceneDelivery> Pending();
    /// <summary>确认已接收或已失效的投递。</summary>
    /// <param name="eventId">已处理的事件标识。</param>
    void Acknowledge(Guid eventId);
}

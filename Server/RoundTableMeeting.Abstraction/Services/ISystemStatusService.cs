using RoundTableMeeting.Abstraction.Contracts;

namespace RoundTableMeeting.Abstraction.Services;

/// <summary>
/// 定义系统状态查询用例
/// </summary>
public interface ISystemStatusService
{
    /// <summary>
    /// 获取当前服务、数据库和运行环境状态
    /// </summary>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <returns>系统当前的状态快照。</returns>
    Task<SystemStatusDto> GetStatusAsync(CancellationToken cancellationToken = default);
}

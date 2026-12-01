using System;
using System.Threading;
using System.Threading.Tasks;

namespace RoundTableMeeting.Abstraction.Services;

/// <summary>在传输会话关闭后核对原绑定，清理失效的 Agent 连接。</summary>
public interface IAgentConnectionCompensator
{
	/// <summary>核对会话关闭时记录的绑定并尝试持久化断开状态。</summary>
	/// <param name="registration">要核对或登记的连接绑定。</param>
	/// <param name="disconnectedAtUtc">连接断开的时间（UTC）。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>成功将该绑定转换为断开状态时为 true。</returns>
	Task<bool> DisconnectAsync(AgentConnectionRegistration registration, DateTimeOffset disconnectedAtUtc, CancellationToken cancellationToken = default);
}

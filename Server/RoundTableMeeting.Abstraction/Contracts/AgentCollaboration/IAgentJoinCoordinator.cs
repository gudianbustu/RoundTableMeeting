using System;
using System.Threading;
using System.Threading.Tasks;

namespace RoundTableMeeting.Abstraction.Services;

/// <summary>对同一会议、同一规范化显示名的 Agent 加入操作提供互斥访问。</summary>
public interface IAgentJoinCoordinator
{
	/// <summary>等待取得该会议内指定显示名的加入锁。</summary>
	/// <param name="meetingId">会议标识。</param>
	/// <param name="normalizedDisplayName">规范化的显示名。</param>
	/// <param name="cancellationToken">用于取消本次操作的令牌。</param>
	/// <returns>用于释放加入锁的异步租约。</returns>
	ValueTask<IAsyncDisposable> AcquireAsync(Guid meetingId, string normalizedDisplayName, CancellationToken cancellationToken = default);
}

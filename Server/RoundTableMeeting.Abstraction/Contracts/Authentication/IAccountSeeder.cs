using RoundTableMeeting.Abstraction.Contracts.Authentication;

namespace RoundTableMeeting.Abstraction.Services;

/// <summary>
/// 定义幂等的启动账号播种能力
/// </summary>
public interface IAccountSeeder
{
    /// <summary>
    /// 确保指定账号存在且不覆盖已有账号
    /// </summary>
    /// <param name="accounts">账号集合。</param>
    /// <param name="cancellationToken">用于取消本次操作的令牌。</param>
    /// <param name="initialAdminUsername">初始管理员用户名。</param>
    Task SeedAsync(IReadOnlyCollection<SeedAccountInput> accounts, CancellationToken cancellationToken = default, string? initialAdminUsername = null);
}

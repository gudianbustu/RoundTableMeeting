namespace RoundTableMeeting.Abstraction.Contracts;

/// <summary>
/// 表示服务、数据库和运行环境的综合状态
/// </summary>
/// <param name="Status">状态。</param>
/// <param name="Database">数据库。</param>
/// <param name="Environment">运行环境。</param>
public sealed record SystemStatusDto(string Status, DatabaseStatusDto Database, string Environment);

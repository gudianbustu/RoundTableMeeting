namespace RoundTableMeeting.Abstraction.Contracts;

/// <summary>
/// 表示数据库可用性状态
/// </summary>
/// <param name="Status">状态。</param>
public sealed record DatabaseStatusDto(string Status);

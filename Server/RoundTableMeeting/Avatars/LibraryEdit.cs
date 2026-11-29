using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Configuration;

namespace RoundTableMeeting.Avatars;

/// <summary>头像库编辑操作。</summary>
/// <param name="Action">要执行的操作。</param>
/// <param name="Group">分组。</param>
/// <param name="Name">名称。</param>
/// <param name="Direction">方向。</param>
/// <param name="Target">目标。</param>
/// <param name="After">查询的下界。</param>
public sealed record LibraryEdit(string Action, string? Group, string? Name, int Direction = 0, string? Target = null, bool After = false);

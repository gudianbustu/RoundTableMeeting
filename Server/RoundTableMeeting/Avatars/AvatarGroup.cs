using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Configuration;

namespace RoundTableMeeting.Avatars;

/// <summary>头像分组。</summary>
/// <param name="Name">名称。</param>
/// <param name="Items">条目列表。</param>
public sealed record AvatarGroup(string Name, IReadOnlyList<AvatarEntry> Items);

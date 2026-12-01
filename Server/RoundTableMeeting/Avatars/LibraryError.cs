using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Configuration;

namespace RoundTableMeeting.Avatars;

/// <summary>头像库错误。</summary>
/// <param name="message">消息。</param>
/// <param name="status">状态。</param>
internal sealed class LibraryError(string message, int status = 400) : Exception(message)
{
    internal int Status { get; } = status;
}

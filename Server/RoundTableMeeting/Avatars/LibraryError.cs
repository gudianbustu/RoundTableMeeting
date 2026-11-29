using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Configuration;

namespace RoundTableMeeting.Avatars;

internal sealed class LibraryError(string message, int status = 400) : Exception(message)
{
    internal int Status { get; } = status;
}

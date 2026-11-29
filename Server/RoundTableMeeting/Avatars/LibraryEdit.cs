using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using RoundTableMeeting.Domain.Repositories;
using RoundTableMeeting.Repository.Sqlite.Configuration;

namespace RoundTableMeeting.Avatars;

public sealed record LibraryEdit(string Action, string? Group, string? Name, int Direction = 0, string? Target = null, bool After = false);

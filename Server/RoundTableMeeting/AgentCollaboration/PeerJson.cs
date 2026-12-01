using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol;

namespace RoundTableMeeting.AgentCollaboration;

/// <summary>对端JSON。</summary>
internal static class PeerJson
{
    // The wire format is independent of MVC's configured enum naming policy.
    internal static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web);
}

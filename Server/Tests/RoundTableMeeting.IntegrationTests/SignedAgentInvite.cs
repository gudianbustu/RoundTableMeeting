using System.Net.Http.Json;
using System.Text.Json;

namespace RoundTableMeeting.IntegrationTests;

internal static class SignedAgentInvite
{
    internal const string Avatar = "/Avatars/%E6%A8%A1%E5%9E%8B/Claude.png";

    internal static async Task<string> Link(HttpClient inviter, Guid meetingId, string name)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/meetings/{meetingId}/agent-invitations")
        { Content = JsonContent.Create(new { displayName = name, avatarId = Avatar }) };
        request.Headers.Add("Origin", "http://localhost:5173");
        using var response = await inviter.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return new Uri(inviter.BaseAddress!, "agent/invite?t=" + body.GetProperty("signedTicket").GetString()).AbsoluteUri;
    }

    internal static async Task<Dictionary<string, object?>> Args(HttpClient inviter, Guid meetingId, string name)
        => new() { ["link"] = await Link(inviter, meetingId, name) };
}

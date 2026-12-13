using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace RoundTableMeeting.IntegrationTests;

internal static class MeetingHttpTestHelpers
{
    internal static HttpClient CreateBrowserClient(TestApplicationFactory factory)
	{
		return factory.CreateClient(new WebApplicationFactoryClientOptions
		{
			AllowAutoRedirect = false,
			HandleCookies = true
		});
	}

	internal static async Task<(Guid MeetingId, string MeetingCode)> CreateMeetingAsync(HttpClient client, string name)
	{
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "/api/meetings")
		{
			Content = JsonContent.Create(new
			{
				creationRequestId = Guid.NewGuid(),
				sceneId = "meeting",
				name = name
			})
		};
		request.Headers.TryAddWithoutValidation("Origin", "http://localhost:5173");
		HttpResponseMessage response = await client.SendAsync(request);
		JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		return (
			MeetingId: body.GetProperty("meeting").GetProperty("meetingId").GetGuid(),
			MeetingCode: body.GetProperty("invitation").GetProperty("meetingCode").GetString()
				?? throw new InvalidDataException("The meeting response did not contain an invitation code."));
	}

	internal static async Task LoginAsync(HttpClient client, string username, string password)
	{
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
		{
			Content = JsonContent.Create(new { username, password })
		};
		request.Headers.TryAddWithoutValidation("Origin", "http://localhost:5173");
		Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
	}

	internal static async Task<JsonElement> ReadChatPageAsync(HttpClient client, Guid meetingId, object? query = null)
	{
		var ct = TestContext.Current.CancellationToken;
		using var response = await client.PostAsJsonAsync($"/api/rooms/{meetingId}/chat/historyPage", query ?? new { }, ct);
		response.EnsureSuccessStatusCode();
		return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
	}

	internal static async Task PostHumanMessageAsync(HttpClient client, Guid meetingId, string content)
	{
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, $"/api/meetings/{meetingId}/messages")
		{
			Content = JsonContent.Create(new
			{
				visibility = "public",
				clientSubmissionId = Guid.NewGuid(),
				content = content
			})
		};
		request.Headers.TryAddWithoutValidation("Origin", "http://localhost:5173");
		Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(request)).StatusCode);
	}
}

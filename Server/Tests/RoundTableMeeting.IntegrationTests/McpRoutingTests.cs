using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Net.Http.Headers;

namespace RoundTableMeeting.IntegrationTests;

public sealed class McpRoutingTests
{
    [Fact]
	public async Task McpPathsNeverFallThroughToTheSpaDocument()
	{
		using TestApplicationFactory factory = new TestApplicationFactory();
		using HttpClient client = CreateAnonymousClient(factory);
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "/mcp/not-a-route");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.NotEqual<string>("text/html", response.Content.Headers.ContentType?.MediaType);
		Assert.DoesNotContain("<!doctype html", body, StringComparison.OrdinalIgnoreCase);
	}

	private static HttpClient CreateAnonymousClient(TestApplicationFactory factory)
	{
		return factory.CreateClient(new WebApplicationFactoryClientOptions
		{
			AllowAutoRedirect = false,
			HandleCookies = false
		});
	}
}

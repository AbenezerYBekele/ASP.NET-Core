using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace TaskFlow.Api.Tests;

/// <summary>Each test uses its own client addresses, because the limits last for the life of the app.</summary>
public sealed class AuthRateLimitingTests(ProxiedApiFactory factory) : IClassFixture<ProxiedApiFactory>
{
    [Fact]
    public async Task Clients_behind_a_trusted_proxy_each_have_their_own_login_limit()
    {
        for (var i = 0; i < ProxiedApiFactory.AuthLimit; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await FailedLoginAsync("203.0.113.1")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await FailedLoginAsync("203.0.113.1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await FailedLoginAsync("203.0.113.2")).StatusCode);
    }

    [Fact]
    public async Task An_untrusted_client_cannot_escape_the_limit_by_forging_forwarded_headers()
    {
        for (var i = 0; i < ProxiedApiFactory.AuthLimit; i++)
        {
            await FailedLoginAsync($"192.0.2.{i}", connectionIp: "198.51.100.7");
        }

        var response = await FailedLoginAsync("192.0.2.99", connectionIp: "198.51.100.7");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task A_client_cannot_escape_the_limit_by_adding_addresses_before_the_proxys()
    {
        // The proxy appends the real address; anything to its left was sent by the client.
        for (var i = 0; i < ProxiedApiFactory.AuthLimit; i++)
        {
            await FailedLoginAsync($"192.0.2.{i}, 203.0.113.3");
        }

        var response = await FailedLoginAsync("192.0.2.99, 203.0.113.3");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task Token_refresh_and_account_info_do_not_use_up_the_login_limit()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.4");
        var credentials = new { email = "refresh@example.com", password = ApiTestExtensions.Password };
        (await client.PostAsJsonAsync("/api/auth/register", credentials)).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        var tokens = await login.Content.ReadFromJsonAsync<JsonElement>();
        var refreshToken = tokens.GetProperty("refreshToken").GetString();

        for (var i = 0; i <= ProxiedApiFactory.AuthLimit; i++)
        {
            var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        }

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/manage/info")).StatusCode);

        // Register and login used two of the three permits, so one more login still works, and then no more.
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/login", credentials)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/auth/login", credentials)).StatusCode);
    }

    private async Task<HttpResponseMessage> FailedLoginAsync(string forwardedFor, string connectionIp = ProxiedApiFactory.ProxyIp)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { email = "nobody@example.com", password = "Wrong-passw0rd" }),
        };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        request.Headers.Add(ProxiedApiFactory.ConnectionIpHeader, connectionIp);
        return await factory.CreateClient().SendAsync(request);
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace TaskFlow.Api.Tests;

public sealed class AuthTests(TaskFlowApiFactory factory) : IClassFixture<TaskFlowApiFactory>
{
    [Fact]
    public async Task Health_check_is_anonymous_and_reports_healthy()
    {
        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Api_without_a_token_returns_401_problem_details()
    {
        var response = await factory.CreateClient().GetAsync("/api/projects");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Api_with_an_invalid_token_returns_401()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-token");

        var response = await client.GetAsync("/api/projects");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Register_rejects_a_weak_password()
    {
        var response = await factory.CreateClient().PostAsJsonAsync(
            "/api/auth/register", new { email = "weak@example.com", password = "short" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("PasswordTooShort", await response.ReadValidationErrorKeysAsync());
    }

    [Fact]
    public async Task Account_locks_after_five_failed_logins()
    {
        var client = factory.CreateClient();
        var email = $"lockout-{Guid.NewGuid():N}@example.com";
        (await client.PostAsJsonAsync("/api/auth/register", new { email, password = ApiTestExtensions.Password }))
            .EnsureSuccessStatusCode();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var failed = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Wrong-passw0rd" });
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        // The right password no longer works while the account is locked.
        var locked = await client.PostAsJsonAsync("/api/auth/login", new { email, password = ApiTestExtensions.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        var problem = await locked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("LockedOut", problem.GetProperty("detail").GetString());
    }
}

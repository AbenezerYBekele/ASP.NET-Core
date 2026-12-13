using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TaskFlow.Api.Contracts;

namespace TaskFlow.Api.Tests;

public static class ApiTestExtensions
{
    public const string Password = "Passw0rd!";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Registers a new user, logs in, and returns a client that sends their bearer token.</summary>
    public static async Task<HttpClient> CreateUserClientAsync(this TaskFlowApiFactory factory)
    {
        var client = factory.CreateClient();
        var email = $"user-{Guid.NewGuid():N}@example.com";

        var register = await client.PostAsJsonAsync("/api/auth/register", new { email, password = Password });
        register.EnsureSuccessStatusCode();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(client, email));
        return client;
    }

    public static async Task<string> LoginAsync(HttpClient client, string email, string password = Password)
    {
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        login.EnsureSuccessStatusCode();
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("accessToken").GetString()!;
    }

    public static async Task<ProjectResponse> CreateProjectAsync(this HttpClient client, string? name = null)
    {
        var response = await client.PostAsJsonAsync("/api/projects", new { name = name ?? $"Project {Guid.NewGuid():N}" });
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<ProjectResponse>();
    }

    public static async Task<TaskResponse> CreateTaskAsync(this HttpClient client, int projectId, object task)
    {
        var response = await client.PostAsJsonAsync($"/api/projects/{projectId}/tasks", task);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<TaskResponse>();
    }

    public static Task<HttpResponseMessage> PutJsonAsync(this HttpClient client, string url, object body) =>
        client.PutAsJsonAsync(url, body);

    public static Task<HttpResponseMessage> PatchJsonAsync(this HttpClient client, string url, object body) =>
        client.PatchAsJsonAsync(url, body);

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Json))
        ?? throw new InvalidOperationException($"Response body was empty ({(int)response.StatusCode}).");

    /// <summary>The field names in a 400 validation problem response.</summary>
    public static async Task<IReadOnlyCollection<string>> ReadValidationErrorKeysAsync(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("errors").EnumerateObject().Select(e => e.Name).ToList();
    }
}

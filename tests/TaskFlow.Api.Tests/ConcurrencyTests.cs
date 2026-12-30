using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.Contracts;

namespace TaskFlow.Api.Tests;

/// <summary>
/// Two requests can both see a project name as free before either one saves.
/// The unique index then rejects the second write, which must be a 409 and not a 500.
/// </summary>
public sealed class ConcurrencyTests(RacingApiFactory factory) : IClassFixture<RacingApiFactory>
{
    [Fact]
    public async Task Creating_a_name_that_another_request_takes_first_returns_409()
    {
        var client = await factory.CreateUserClientAsync();
        factory.BeforeNextSave(() => client.CreateProjectAsync("Race"));

        var response = await client.PostAsJsonAsync("/api/projects", new { name = "race" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var projects = await (await client.GetAsync("/api/projects")).ReadAsync<PagedResponse<ProjectResponse>>();
        Assert.Equal(["Race"], projects.Items.Select(p => p.Name));
    }

    [Fact]
    public async Task Renaming_to_a_name_that_another_request_takes_first_returns_409()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync("Original");
        factory.BeforeNextSave(() => client.CreateProjectAsync("Race"));

        var response = await client.PutJsonAsync($"/api/projects/{project.Id}", new { name = "Race" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var unchanged = await (await client.GetAsync($"/api/projects/{project.Id}")).ReadAsync<ProjectResponse>();
        Assert.Equal("Original", unchanged.Name);
    }
}

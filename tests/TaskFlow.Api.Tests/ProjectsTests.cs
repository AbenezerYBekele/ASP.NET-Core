using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.Contracts;

namespace TaskFlow.Api.Tests;

public sealed class ProjectsTests(TaskFlowApiFactory factory) : IClassFixture<TaskFlowApiFactory>
{
    [Fact]
    public async Task Create_returns_201_with_location_and_trims_input()
    {
        var client = await factory.CreateUserClientAsync();
        var now = factory.Clock.GetUtcNow().UtcDateTime;

        var response = await client.PostAsJsonAsync("/api/projects", new { name = "  Website relaunch  ", description = "   " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.ReadAsync<ProjectResponse>();
        Assert.Equal("Website relaunch", created.Name);
        Assert.Null(created.Description);
        Assert.Equal(0, created.TaskCount);
        Assert.Equal(now, created.CreatedAt);

        var fetched = await (await client.GetAsync(response.Headers.Location)).ReadAsync<ProjectResponse>();
        Assert.Equal(created, fetched);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_without_a_name_returns_400_for_that_field(string name)
    {
        var client = await factory.CreateUserClientAsync();

        var response = await client.PostAsJsonAsync("/api/projects", new { name });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["Name"], await response.ReadValidationErrorKeysAsync());
    }

    [Fact]
    public async Task Create_with_a_name_over_100_characters_returns_400()
    {
        var client = await factory.CreateUserClientAsync();

        var response = await client.PostAsJsonAsync("/api/projects", new { name = new string('a', 101) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_with_a_name_you_already_use_returns_409_ignoring_case()
    {
        var client = await factory.CreateUserClientAsync();
        await client.CreateProjectAsync("Website");

        var response = await client.PostAsJsonAsync("/api/projects", new { name = "WEBSITE" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Update_replaces_fields_and_sets_updatedAt()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync("Old name");
        factory.Clock.Advance(TimeSpan.FromMinutes(5));

        var response = await client.PutJsonAsync($"/api/projects/{project.Id}", new { name = "New name", description = "Now with a description" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsync<ProjectResponse>();
        Assert.Equal("New name", updated.Name);
        Assert.Equal("Now with a description", updated.Description);
        Assert.Equal(project.CreatedAt, updated.CreatedAt);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, updated.UpdatedAt);
    }

    [Fact]
    public async Task Update_can_change_the_case_of_its_own_name_but_not_take_another_projects_name()
    {
        var client = await factory.CreateUserClientAsync();
        var alpha = await client.CreateProjectAsync("Alpha");
        await client.CreateProjectAsync("Beta");

        var recased = await client.PutJsonAsync($"/api/projects/{alpha.Id}", new { name = "ALPHA" });
        var taken = await client.PutJsonAsync($"/api/projects/{alpha.Id}", new { name = "beta" });

        Assert.Equal(HttpStatusCode.OK, recased.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
    }

    [Fact]
    public async Task Delete_removes_the_project_and_its_tasks()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();
        var task = await client.CreateTaskAsync(project.Id, new { title = "Doomed" });

        var delete = await client.DeleteAsync($"/api/projects/{project.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/projects/{project.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/projects/{project.Id}/tasks/{task.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/projects/{project.Id}")).StatusCode);
    }

    [Fact]
    public async Task List_is_sorted_by_name_and_paged()
    {
        var client = await factory.CreateUserClientAsync();
        await client.CreateProjectAsync("Charlie");
        await client.CreateProjectAsync("alpha");
        await client.CreateProjectAsync("Bravo");

        var first = await (await client.GetAsync("/api/projects?pageSize=2")).ReadAsync<PagedResponse<ProjectResponse>>();
        var second = await (await client.GetAsync("/api/projects?pageSize=2&page=2")).ReadAsync<PagedResponse<ProjectResponse>>();

        Assert.Equal(["alpha", "Bravo"], first.Items.Select(p => p.Name));
        Assert.Equal(["Charlie"], second.Items.Select(p => p.Name));
        Assert.Equal(3, first.TotalCount);
        Assert.Equal(2, first.TotalPages);
    }

    [Fact]
    public async Task List_search_is_case_insensitive()
    {
        var client = await factory.CreateUserClientAsync();
        await client.CreateProjectAsync("Mobile app");
        await client.CreateProjectAsync("Marketing site");

        var page = await (await client.GetAsync("/api/projects?search=APP")).ReadAsync<PagedResponse<ProjectResponse>>();

        Assert.Equal(["Mobile app"], page.Items.Select(p => p.Name));
    }

    [Fact]
    public async Task Summary_counts_tasks_by_status_and_overdue()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();
        var yesterday = TaskFlowApiFactory.Today.AddDays(-1);
        await client.CreateTaskAsync(project.Id, new { title = "Overdue", dueDate = yesterday });
        await client.CreateTaskAsync(project.Id, new { title = "Started", status = "InProgress" });
        await client.CreateTaskAsync(project.Id, new { title = "Finished late", status = "Done", dueDate = yesterday });
        await client.CreateTaskAsync(project.Id, new { title = "Finished", status = "Done" });

        var summary = await (await client.GetAsync($"/api/projects/{project.Id}/summary")).ReadAsync<ProjectSummaryResponse>();

        Assert.Equal(new ProjectSummaryResponse(project.Id, Total: 4, Todo: 1, InProgress: 1, Done: 2, Overdue: 1, CompletionRate: 0.5), summary);
    }

    [Fact]
    public async Task Summary_of_an_empty_project_is_all_zeros()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();

        var summary = await (await client.GetAsync($"/api/projects/{project.Id}/summary")).ReadAsync<ProjectSummaryResponse>();

        Assert.Equal(new ProjectSummaryResponse(project.Id, 0, 0, 0, 0, 0, 0), summary);
    }

    [Fact]
    public async Task Unknown_project_returns_404_problem_details()
    {
        var client = await factory.CreateUserClientAsync();

        var response = await client.GetAsync("/api/projects/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}

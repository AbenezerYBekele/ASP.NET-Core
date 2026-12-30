using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.Contracts;
using TaskFlow.Api.Domain;

namespace TaskFlow.Api.Tests;

public sealed class TasksTests(TaskFlowApiFactory factory) : IClassFixture<TaskFlowApiFactory>
{
    private static readonly DateOnly Today = TaskFlowApiFactory.Today;

    [Fact]
    public async Task Create_applies_defaults_and_returns_location()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();

        var response = await client.PostAsJsonAsync($"/api/projects/{project.Id}/tasks", new { title = " Write copy " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var task = await response.ReadAsync<TaskResponse>();
        Assert.Equal("Write copy", task.Title);
        Assert.Equal(TaskItemStatus.Todo, task.Status);
        Assert.Equal(TaskPriority.Medium, task.Priority);
        Assert.Null(task.CompletedAt);
        Assert.False(task.IsOverdue);
        Assert.Equal($"/api/projects/{project.Id}/tasks/{task.Id}", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task Create_in_an_unknown_project_returns_404()
    {
        var client = await factory.CreateUserClientAsync();

        var response = await client.PostAsJsonAsync("/api/projects/999999/tasks", new { title = "Orphan" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Status_change_to_done_records_completion_and_reopening_clears_it()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();
        var task = await client.CreateTaskAsync(project.Id, new { title = "Ship it" });
        var url = $"/api/projects/{project.Id}/tasks/{task.Id}";
        factory.Clock.Advance(TimeSpan.FromMinutes(3));

        var done = await (await client.PatchJsonAsync($"{url}/status", new { status = "Done" })).ReadAsync<TaskResponse>();
        var reopened = await (await client.PatchJsonAsync($"{url}/status", new { status = "InProgress" })).ReadAsync<TaskResponse>();

        Assert.Equal(TaskItemStatus.Done, done.Status);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, done.CompletedAt);
        Assert.Equal(TaskItemStatus.InProgress, reopened.Status);
        Assert.Null(reopened.CompletedAt);
    }

    [Fact]
    public async Task Status_change_without_a_status_returns_400()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();
        var task = await client.CreateTaskAsync(project.Id, new { title = "Ship it" });

        var response = await client.PatchJsonAsync($"/api/projects/{project.Id}/tasks/{task.Id}/status", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["Status"], await response.ReadValidationErrorKeysAsync());
    }

    [Fact]
    public async Task Put_replaces_every_field()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();
        var task = await client.CreateTaskAsync(project.Id, new { title = "Draft", description = "Old", priority = "Low", dueDate = Today });

        var response = await client.PutJsonAsync(
            $"/api/projects/{project.Id}/tasks/{task.Id}",
            new { title = "Final", status = "InProgress", priority = "High" });

        var updated = await response.ReadAsync<TaskResponse>();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Final", updated.Title);
        Assert.Null(updated.Description);
        Assert.Null(updated.DueDate);
        Assert.Equal(TaskItemStatus.InProgress, updated.Status);
        Assert.Equal(TaskPriority.High, updated.Priority);
    }

    [Fact]
    public async Task List_filters_by_status_and_priority()
    {
        var (client, projectId) = await ProjectWithTasksAsync(
            new { title = "A", status = "Todo", priority = "High" },
            new { title = "B", status = "Done", priority = "High" },
            new { title = "C", status = "Todo", priority = "Low" });

        var page = await ListAsync(client, projectId, "status=Todo&priority=High");

        Assert.Equal(["A"], page.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task List_search_matches_title_or_description_and_treats_wildcards_literally()
    {
        var (client, projectId) = await ProjectWithTasksAsync(
            new { title = "Load test at 100% traffic" },
            new { title = "Load test at 1000 users" },
            new { title = "Fix login", description = "Users see a 100% CPU spike" },
            new { title = "Rename user_id column" },
            new { title = "Rename userXid column" });

        var percent = await ListAsync(client, projectId, "search=100%25&sort=title");
        var underscore = await ListAsync(client, projectId, "search=USER_ID");

        Assert.Equal(["Fix login", "Load test at 100% traffic"], percent.Items.Select(t => t.Title));
        Assert.Equal(["Rename user_id column"], underscore.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Overdue_means_past_due_and_not_done()
    {
        var (client, projectId) = await ProjectWithTasksAsync(
            new { title = "Late", dueDate = Today.AddDays(-1) },
            new { title = "Due today", dueDate = Today },
            new { title = "Late but done", dueDate = Today.AddDays(-1), status = "Done" },
            new { title = "No due date" });

        var overdue = await ListAsync(client, projectId, "overdue=true");
        var notOverdue = await ListAsync(client, projectId, "overdue=false&sort=title");

        Assert.Equal(["Late"], overdue.Items.Select(t => t.Title));
        Assert.True(overdue.Items.Single().IsOverdue);
        Assert.Equal(["Due today", "Late but done", "No due date"], notOverdue.Items.Select(t => t.Title));
        Assert.All(notOverdue.Items, t => Assert.False(t.IsOverdue));
    }

    [Fact]
    public async Task Sorting_by_due_date_keeps_tasks_without_one_last_in_both_directions()
    {
        var (client, projectId) = await ProjectWithTasksAsync(
            new { title = "None" },
            new { title = "Later", dueDate = Today.AddDays(5) },
            new { title = "Sooner", dueDate = Today.AddDays(1) });

        var ascending = await ListAsync(client, projectId, "sort=dueDate");
        var descending = await ListAsync(client, projectId, "sort=-dueDate");

        Assert.Equal(["Sooner", "Later", "None"], ascending.Items.Select(t => t.Title));
        Assert.Equal(["Later", "Sooner", "None"], descending.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Sorting_by_priority_descending_puts_high_first()
    {
        var (client, projectId) = await ProjectWithTasksAsync(
            new { title = "Medium", priority = "Medium" },
            new { title = "Low", priority = "Low" },
            new { title = "High", priority = "High" });

        var page = await ListAsync(client, projectId, "sort=-priority");

        Assert.Equal(["High", "Medium", "Low"], page.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task Default_order_is_newest_first_and_pages_do_not_overlap()
    {
        // All five are created at the same instant, so the id tie-breaker decides the order.
        var (client, projectId) = await ProjectWithTasksAsync(
            new { title = "1" }, new { title = "2" }, new { title = "3" }, new { title = "4" }, new { title = "5" });

        var first = await ListAsync(client, projectId, "pageSize=2");
        var second = await ListAsync(client, projectId, "pageSize=2&page=2");
        var third = await ListAsync(client, projectId, "pageSize=2&page=3");

        Assert.Equal(["5", "4"], first.Items.Select(t => t.Title));
        Assert.Equal(["3", "2"], second.Items.Select(t => t.Title));
        Assert.Equal(["1"], third.Items.Select(t => t.Title));
        Assert.Equal(5, first.TotalCount);
        Assert.Equal(3, first.TotalPages);
    }

    [Theory]
    [InlineData("sort=bogus", "Sort")]
    [InlineData("sort=title;drop", "Sort")]
    [InlineData("pageSize=101", "PageSize")]
    [InlineData("page=0", "Page")]
    [InlineData("status=Archived", "Status")]
    public async Task List_rejects_invalid_query_parameters(string query, string field)
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();

        var response = await client.GetAsync($"/api/projects/{project.Id}/tasks?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, await response.ReadValidationErrorKeysAsync());
    }

    [Theory]
    [InlineData("""{ "title": "x", "priority": "Urgent" }""")]
    [InlineData("""{ "title": "x", "priority": 2 }""")]
    [InlineData("""{ "title": "x", "priority": "2" }""")]
    [InlineData("""{ "title": "x", "priority": "Medium, High" }""")]
    [InlineData("""{ "title": "x", "priority": "Low, High" }""")]
    public async Task Create_rejects_unknown_or_numeric_enum_values_with_a_single_clear_error(string json)
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();

        var response = await client.PostAsync(
            $"/api/projects/{project.Id}/tasks",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["$.priority"], await response.ReadValidationErrorKeysAsync());
        Assert.DoesNotContain("TaskFlow.Api", await response.Content.ReadAsStringAsync());

        // Nothing was stored, and the list still works.
        Assert.Empty((await ListAsync(client, project.Id, "")).Items);
    }

    [Fact]
    public async Task Combined_status_names_are_rejected_and_leave_the_task_unchanged()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();
        var task = await client.CreateTaskAsync(project.Id, new { title = "x" });
        var url = $"/api/projects/{project.Id}/tasks/{task.Id}";

        var patch = await client.PatchJsonAsync($"{url}/status", new { status = "InProgress, Done" });
        var put = await client.PutJsonAsync(url, new { title = "x", status = "InProgress, Done" });

        Assert.Equal(HttpStatusCode.BadRequest, patch.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        Assert.Equal(TaskItemStatus.Todo, (await (await client.GetAsync(url)).ReadAsync<TaskResponse>()).Status);
    }

    [Theory]
    [InlineData("sort=")]
    [InlineData("sort=%20")]
    public async Task An_empty_sort_uses_the_default_order(string query)
    {
        var (client, projectId) = await ProjectWithTasksAsync(new { title = "older" }, new { title = "newer" });

        var page = await ListAsync(client, projectId, query);

        Assert.Equal(["newer", "older"], page.Items.Select(t => t.Title));
    }

    [Fact]
    public async Task A_task_is_not_reachable_through_a_different_project_of_the_same_user()
    {
        var client = await factory.CreateUserClientAsync();
        var first = await client.CreateProjectAsync();
        var second = await client.CreateProjectAsync();
        var task = await client.CreateTaskAsync(first.Id, new { title = "Belongs to first" });

        var response = await client.GetAsync($"/api/projects/{second.Id}/tasks/{task.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_removes_the_task()
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();
        var task = await client.CreateTaskAsync(project.Id, new { title = "Temporary" });
        var url = $"/api/projects/{project.Id}/tasks/{task.Id}";

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(url)).StatusCode);
    }

    private async Task<(HttpClient Client, int ProjectId)> ProjectWithTasksAsync(params object[] tasks)
    {
        var client = await factory.CreateUserClientAsync();
        var project = await client.CreateProjectAsync();
        foreach (var task in tasks)
        {
            await client.CreateTaskAsync(project.Id, task);
        }

        return (client, project.Id);
    }

    private static async Task<PagedResponse<TaskResponse>> ListAsync(HttpClient client, int projectId, string query)
    {
        var response = await client.GetAsync($"/api/projects/{projectId}/tasks?{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<PagedResponse<TaskResponse>>();
    }
}

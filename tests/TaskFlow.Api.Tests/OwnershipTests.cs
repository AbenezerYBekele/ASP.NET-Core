using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.Contracts;

namespace TaskFlow.Api.Tests;

/// <summary>
/// One user can never read or change another user's data. Their resources answer 404,
/// exactly like ids that do not exist, so ids cannot be probed.
/// </summary>
public sealed class OwnershipTests(TaskFlowApiFactory factory) : IClassFixture<TaskFlowApiFactory>
{
    [Fact]
    public async Task Another_users_project_and_tasks_are_invisible_and_unchangeable()
    {
        var owner = await factory.CreateUserClientAsync();
        var intruder = await factory.CreateUserClientAsync();
        var project = await owner.CreateProjectAsync("Private");
        var task = await owner.CreateTaskAsync(project.Id, new { title = "Secret" });
        var projectUrl = $"/api/projects/{project.Id}";
        var taskUrl = $"{projectUrl}/tasks/{task.Id}";

        HttpResponseMessage[] attempts =
        [
            await intruder.GetAsync(projectUrl),
            await intruder.GetAsync($"{projectUrl}/summary"),
            await intruder.PutJsonAsync(projectUrl, new { name = "Hijacked" }),
            await intruder.DeleteAsync(projectUrl),
            await intruder.GetAsync($"{projectUrl}/tasks"),
            await intruder.PostAsJsonAsync($"{projectUrl}/tasks", new { title = "Injected" }),
            await intruder.GetAsync(taskUrl),
            await intruder.PutJsonAsync(taskUrl, new { title = "Hijacked" }),
            await intruder.PatchJsonAsync($"{taskUrl}/status", new { status = "Done" }),
            await intruder.DeleteAsync(taskUrl),
        ];

        Assert.All(attempts, response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));

        var intrudersProjects = await (await intruder.GetAsync("/api/projects")).ReadAsync<PagedResponse<ProjectResponse>>();
        Assert.Empty(intrudersProjects.Items);

        // The owner's data is untouched.
        var ownersProject = await (await owner.GetAsync(projectUrl)).ReadAsync<ProjectResponse>();
        var ownersTask = await (await owner.GetAsync(taskUrl)).ReadAsync<TaskResponse>();
        Assert.Equal("Private", ownersProject.Name);
        Assert.Equal(1, ownersProject.TaskCount);
        Assert.Equal("Secret", ownersTask.Title);
        Assert.Equal(Domain.TaskItemStatus.Todo, ownersTask.Status);
    }

    [Fact]
    public async Task Different_users_can_use_the_same_project_name()
    {
        var first = await factory.CreateUserClientAsync();
        var second = await factory.CreateUserClientAsync();
        await first.CreateProjectAsync("Groceries");

        var response = await second.PostAsJsonAsync("/api/projects", new { name = "Groceries" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}

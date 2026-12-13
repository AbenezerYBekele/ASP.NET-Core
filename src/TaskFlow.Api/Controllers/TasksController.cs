using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Api.Contracts;
using TaskFlow.Api.Infrastructure;
using TaskFlow.Api.Services;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/projects/{projectId:int}/tasks")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
[ProducesResponseType(StatusCodes.Status429TooManyRequests)]
public sealed class TasksController(TaskService tasks) : ControllerBase
{
    /// <summary>Lists a project's tasks, with filtering, search, sorting and paging.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<TaskResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<TaskResponse>>> List(int projectId, [FromQuery] TaskQuery query, CancellationToken ct) =>
        await tasks.ListAsync(User.GetUserId(), projectId, query, ct) is { } page ? page : NotFound();

    /// <summary>Gets one task.</summary>
    [HttpGet("{taskId:int}")]
    [ProducesResponseType<TaskResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TaskResponse>> Get(int projectId, int taskId, CancellationToken ct) =>
        await tasks.GetAsync(User.GetUserId(), projectId, taskId, ct) is { } task ? task : NotFound();

    /// <summary>Adds a task to a project.</summary>
    [HttpPost]
    [ProducesResponseType<TaskResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TaskResponse>> Create(int projectId, TaskRequest request, CancellationToken ct)
    {
        var task = await tasks.CreateAsync(User.GetUserId(), projectId, request, ct);
        return task is null
            ? NotFound()
            : CreatedAtAction(nameof(Get), new { projectId, taskId = task.Id }, task);
    }

    /// <summary>Replaces all of a task's fields.</summary>
    [HttpPut("{taskId:int}")]
    [ProducesResponseType<TaskResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TaskResponse>> Update(int projectId, int taskId, TaskRequest request, CancellationToken ct) =>
        await tasks.UpdateAsync(User.GetUserId(), projectId, taskId, request, ct) is { } task ? task : NotFound();

    /// <summary>Changes only a task's status. Moving to Done records completedAt; reopening clears it.</summary>
    [HttpPatch("{taskId:int}/status")]
    [ProducesResponseType<TaskResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TaskResponse>> SetStatus(int projectId, int taskId, TaskStatusRequest request, CancellationToken ct) =>
        await tasks.SetStatusAsync(User.GetUserId(), projectId, taskId, request.Status!.Value, ct) is { } task ? task : NotFound();

    /// <summary>Deletes a task.</summary>
    [HttpDelete("{taskId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int projectId, int taskId, CancellationToken ct) =>
        await tasks.DeleteAsync(User.GetUserId(), projectId, taskId, ct) ? NoContent() : NotFound();
}

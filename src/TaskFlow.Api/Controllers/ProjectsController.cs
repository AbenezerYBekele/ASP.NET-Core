using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Api.Contracts;
using TaskFlow.Api.Infrastructure;
using TaskFlow.Api.Services;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/projects")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status429TooManyRequests)]
public sealed class ProjectsController(ProjectService projects) : ControllerBase
{
    /// <summary>Lists your projects, sorted by name.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<ProjectResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<ProjectResponse>>> List([FromQuery] ProjectQuery query, CancellationToken ct) =>
        await projects.ListAsync(User.GetUserId(), query, ct);

    /// <summary>Gets one of your projects.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType<ProjectResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectResponse>> Get(int id, CancellationToken ct) =>
        await projects.GetAsync(User.GetUserId(), id, ct) is { } project ? project : NotFound();

    /// <summary>Task counts by status, overdue count and completion rate for a project.</summary>
    [HttpGet("{id:int}/summary")]
    [ProducesResponseType<ProjectSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectSummaryResponse>> Summary(int id, CancellationToken ct) =>
        await projects.GetSummaryAsync(User.GetUserId(), id, ct) is { } summary ? summary : NotFound();

    /// <summary>Creates a project. Names must be unique among your projects, ignoring case.</summary>
    [HttpPost]
    [ProducesResponseType<ProjectResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectResponse>> Create(ProjectRequest request, CancellationToken ct)
    {
        var result = await projects.CreateAsync(User.GetUserId(), request, ct);
        return result.Status switch
        {
            ServiceStatus.Ok => CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value),
            _ => ToProblem(result),
        };
    }

    /// <summary>Replaces a project's name and description.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType<ProjectResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectResponse>> Update(int id, ProjectRequest request, CancellationToken ct)
    {
        var result = await projects.UpdateAsync(User.GetUserId(), id, request, ct);
        return result.Status == ServiceStatus.Ok ? result.Value! : ToProblem(result);
    }

    /// <summary>Deletes a project and all of its tasks.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        await projects.DeleteAsync(User.GetUserId(), id, ct) ? NoContent() : NotFound();

    private ActionResult ToProblem<T>(ServiceResult<T> result) => result.Status switch
    {
        ServiceStatus.NotFound => NotFound(),
        ServiceStatus.Conflict => Problem(statusCode: StatusCodes.Status409Conflict, title: "Project name already in use", detail: result.Error),
        _ => throw new InvalidOperationException($"Unexpected status {result.Status}."),
    };
}

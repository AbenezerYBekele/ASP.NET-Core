using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Contracts;
using TaskFlow.Api.Data;
using TaskFlow.Api.Domain;

namespace TaskFlow.Api.Services;

/// <summary>
/// Task use cases. A task is only reachable through a project the caller owns:
/// every query checks both the project id in the URL and the project's owner.
/// Methods return null when the project or task is not found (or belongs to someone else).
/// </summary>
public sealed class TaskService(AppDbContext db, TimeProvider clock)
{
    public async Task<PagedResponse<TaskResponse>?> ListAsync(string userId, int projectId, TaskQuery query, CancellationToken ct)
    {
        if (!await OwnsProjectAsync(userId, projectId, ct))
        {
            return null;
        }

        var today = Text.Today(clock);
        var tasks = db.Tasks.AsNoTracking().Where(t => t.ProjectId == projectId);

        if (query.Status is { } status)
        {
            tasks = tasks.Where(t => t.Status == status);
        }

        if (query.Priority is { } priority)
        {
            tasks = tasks.Where(t => t.Priority == priority);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = Like.Contains(query.Search.Trim());
            tasks = tasks.Where(t =>
                EF.Functions.Like(t.Title, pattern, Like.EscapeCharacter) ||
                (t.Description != null && EF.Functions.Like(t.Description, pattern, Like.EscapeCharacter)));
        }

        if (query.Overdue is { } overdue)
        {
            tasks = overdue
                ? tasks.Where(t => t.Status != TaskItemStatus.Done && t.DueDate != null && t.DueDate < today)
                : tasks.Where(t => t.Status == TaskItemStatus.Done || t.DueDate == null || t.DueDate >= today);
        }

        var total = await tasks.CountAsync(ct);
        var page = await Sort(tasks, query.Sort ?? TaskQuery.DefaultSort)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(ct);

        var items = page.Select(t => ToResponse(t, today)).ToList();
        return new PagedResponse<TaskResponse>(items, query.Page, query.PageSize, total);
    }

    public async Task<TaskResponse?> GetAsync(string userId, int projectId, int taskId, CancellationToken ct)
    {
        var task = await FindOwned(userId, projectId, taskId).AsNoTracking().FirstOrDefaultAsync(ct);
        return task is null ? null : ToResponse(task, Text.Today(clock));
    }

    public async Task<TaskResponse?> CreateAsync(string userId, int projectId, TaskRequest request, CancellationToken ct)
    {
        if (!await OwnsProjectAsync(userId, projectId, ct))
        {
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var task = new TaskItem
        {
            ProjectId = projectId,
            Title = request.Title.Trim(),
            Description = Text.NullIfBlank(request.Description),
            Priority = request.Priority,
            DueDate = request.DueDate,
            CreatedAt = now,
            UpdatedAt = now,
        };
        task.SetStatus(request.Status, now);

        db.Tasks.Add(task);
        await db.SaveChangesAsync(ct);

        return ToResponse(task, Text.Today(clock));
    }

    public async Task<TaskResponse?> UpdateAsync(string userId, int projectId, int taskId, TaskRequest request, CancellationToken ct)
    {
        var task = await FindOwned(userId, projectId, taskId).FirstOrDefaultAsync(ct);
        if (task is null)
        {
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        task.Title = request.Title.Trim();
        task.Description = Text.NullIfBlank(request.Description);
        task.Priority = request.Priority;
        task.DueDate = request.DueDate;
        task.SetStatus(request.Status, now);
        task.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        return ToResponse(task, Text.Today(clock));
    }

    public async Task<TaskResponse?> SetStatusAsync(string userId, int projectId, int taskId, TaskItemStatus status, CancellationToken ct)
    {
        var task = await FindOwned(userId, projectId, taskId).FirstOrDefaultAsync(ct);
        if (task is null)
        {
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        task.SetStatus(status, now);
        task.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        return ToResponse(task, Text.Today(clock));
    }

    /// <returns>false if the task was not found.</returns>
    public async Task<bool> DeleteAsync(string userId, int projectId, int taskId, CancellationToken ct) =>
        await FindOwned(userId, projectId, taskId).ExecuteDeleteAsync(ct) > 0;

    private IQueryable<TaskItem> FindOwned(string userId, int projectId, int taskId) =>
        db.Tasks.Where(t => t.Id == taskId && t.ProjectId == projectId && t.Project.OwnerId == userId);

    private Task<bool> OwnsProjectAsync(string userId, int projectId, CancellationToken ct) =>
        db.Projects.AnyAsync(p => p.Id == projectId && p.OwnerId == userId, ct);

    // The sort key is validated against TaskQuery.SortPattern before it gets here.
    // Ties are broken by id so pages never overlap or skip rows.
    private static IQueryable<TaskItem> Sort(IQueryable<TaskItem> tasks, string sort)
    {
        var descending = sort.StartsWith('-');
        var ordered = sort.TrimStart('-') switch
        {
            "dueDate" => descending
                ? tasks.OrderBy(t => t.DueDate == null).ThenByDescending(t => t.DueDate)
                : tasks.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate),
            "priority" => descending ? tasks.OrderByDescending(t => t.Priority) : tasks.OrderBy(t => t.Priority),
            "title" => descending
                ? tasks.OrderByDescending(t => EF.Functions.Collate(t.Title, "NOCASE"))
                : tasks.OrderBy(t => EF.Functions.Collate(t.Title, "NOCASE")),
            _ => descending ? tasks.OrderByDescending(t => t.CreatedAt) : tasks.OrderBy(t => t.CreatedAt),
        };

        return descending ? ordered.ThenByDescending(t => t.Id) : ordered.ThenBy(t => t.Id);
    }

    private static TaskResponse ToResponse(TaskItem t, DateOnly today) => new(
        t.Id,
        t.ProjectId,
        t.Title,
        t.Description,
        t.Status,
        t.Priority,
        t.DueDate,
        t.IsOverdue(today),
        t.CreatedAt,
        t.UpdatedAt,
        t.CompletedAt);
}

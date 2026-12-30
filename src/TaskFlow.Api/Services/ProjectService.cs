using System.Linq.Expressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Contracts;
using TaskFlow.Api.Data;
using TaskFlow.Api.Domain;

namespace TaskFlow.Api.Services;

/// <summary>
/// Project use cases. Every query is filtered by the caller's user id, so a project
/// owned by someone else behaves exactly like one that does not exist.
/// </summary>
public sealed class ProjectService(AppDbContext db, TimeProvider clock)
{
    private static readonly Expression<Func<Project, ProjectResponse>> ToResponse = p =>
        new ProjectResponse(p.Id, p.Name, p.Description, p.Tasks.Count, p.CreatedAt, p.UpdatedAt);

    private static readonly Func<Project, ProjectResponse> ToResponseInMemory = ToResponse.Compile();

    public async Task<PagedResponse<ProjectResponse>> ListAsync(string userId, ProjectQuery query, CancellationToken ct)
    {
        var projects = db.Projects.AsNoTracking().Where(p => p.OwnerId == userId);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = Like.Contains(query.Search.Trim());
            projects = projects.Where(p => EF.Functions.Like(p.Name, pattern, Like.EscapeCharacter));
        }

        var total = await projects.CountAsync(ct);
        var items = await projects
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(ToResponse)
            .ToListAsync(ct);

        return new PagedResponse<ProjectResponse>(items, query.Page, query.PageSize, total);
    }

    public Task<ProjectResponse?> GetAsync(string userId, int id, CancellationToken ct) =>
        db.Projects.AsNoTracking()
            .Where(p => p.Id == id && p.OwnerId == userId)
            .Select(ToResponse)
            .FirstOrDefaultAsync(ct);

    public async Task<ServiceResult<ProjectResponse>> CreateAsync(string userId, ProjectRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await IsNameTakenAsync(userId, name, exceptProjectId: null, ct))
        {
            return NameConflict(name);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var project = new Project
        {
            OwnerId = userId,
            Name = name,
            Description = Text.NullIfBlank(request.Description),
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Projects.Add(project);
        if (!await TrySaveUniqueNameAsync(ct))
        {
            return NameConflict(name);
        }

        return ServiceResult<ProjectResponse>.Ok(ToResponseInMemory(project));
    }

    public async Task<ServiceResult<ProjectResponse>> UpdateAsync(string userId, int id, ProjectRequest request, CancellationToken ct)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == id && p.OwnerId == userId, ct);
        if (project is null)
        {
            return ServiceResult<ProjectResponse>.NotFound();
        }

        var name = request.Name.Trim();
        if (await IsNameTakenAsync(userId, name, exceptProjectId: id, ct))
        {
            return NameConflict(name);
        }

        project.Name = name;
        project.Description = Text.NullIfBlank(request.Description);
        project.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        if (!await TrySaveUniqueNameAsync(ct))
        {
            return NameConflict(name);
        }

        var updated = await GetAsync(userId, id, ct);
        return ServiceResult<ProjectResponse>.Ok(updated!);
    }

    /// <returns>false if the caller has no project with this id.</returns>
    public async Task<bool> DeleteAsync(string userId, int id, CancellationToken ct)
    {
        // The database cascades the delete to the project's tasks.
        var deleted = await db.Projects
            .Where(p => p.Id == id && p.OwnerId == userId)
            .ExecuteDeleteAsync(ct);

        return deleted > 0;
    }

    public async Task<ProjectSummaryResponse?> GetSummaryAsync(string userId, int id, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == id && p.OwnerId == userId, ct))
        {
            return null;
        }

        var today = Text.Today(clock);

        // One aggregate query instead of loading the tasks.
        var counts = await db.Tasks
            .Where(t => t.ProjectId == id)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Todo = g.Count(t => t.Status == TaskItemStatus.Todo),
                InProgress = g.Count(t => t.Status == TaskItemStatus.InProgress),
                Done = g.Count(t => t.Status == TaskItemStatus.Done),
                Overdue = g.Count(t => t.Status != TaskItemStatus.Done && t.DueDate != null && t.DueDate < today),
            })
            .FirstOrDefaultAsync(ct);

        if (counts is null)
        {
            return new ProjectSummaryResponse(id, 0, 0, 0, 0, 0, 0);
        }

        var completionRate = Math.Round(counts.Done / (double)counts.Total, 2);
        return new ProjectSummaryResponse(id, counts.Total, counts.Todo, counts.InProgress, counts.Done, counts.Overdue, completionRate);
    }

    // The Name column uses the NOCASE collation, so this comparison ignores case.
    private Task<bool> IsNameTakenAsync(string userId, string name, int? exceptProjectId, CancellationToken ct) =>
        db.Projects.AnyAsync(p => p.OwnerId == userId && p.Name == name && p.Id != exceptProjectId, ct);

    /// <returns>
    /// false if another request took the name after <see cref="IsNameTakenAsync"/> ran.
    /// The unique index on (OwnerId, Name) is what guarantees uniqueness; the earlier check only avoids most failed writes.
    /// </returns>
    private async Task<bool> TrySaveUniqueNameAsync(CancellationToken ct)
    {
        const int sqliteConstraintUnique = 2067; // SQLITE_CONSTRAINT_UNIQUE

        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteExtendedErrorCode: sqliteConstraintUnique })
        {
            return false;
        }
    }

    private static ServiceResult<ProjectResponse> NameConflict(string name) =>
        ServiceResult<ProjectResponse>.Conflict($"You already have a project named '{name}'.");
}

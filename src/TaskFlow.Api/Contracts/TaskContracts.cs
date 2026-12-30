using System.ComponentModel.DataAnnotations;
using TaskFlow.Api.Domain;

namespace TaskFlow.Api.Contracts;

/// <summary>Body for creating or replacing a task.</summary>
public sealed class TaskRequest
{
    [Required]
    [StringLength(TaskItem.TitleMaxLength)]
    public string Title { get; init; } = "";

    [StringLength(TaskItem.DescriptionMaxLength)]
    public string? Description { get; init; }

    public TaskItemStatus Status { get; init; } = TaskItemStatus.Todo;

    public TaskPriority Priority { get; init; } = TaskPriority.Medium;

    public DateOnly? DueDate { get; init; }
}

public sealed class TaskStatusRequest
{
    [Required]
    public TaskItemStatus? Status { get; init; }
}

public sealed class TaskQuery : PagedQuery
{
    public const string DefaultSort = "-createdAt";
    public const string SortPattern = "^-?(createdAt|dueDate|priority|title)$";

    public TaskItemStatus? Status { get; init; }

    public TaskPriority? Priority { get; init; }

    /// <summary>Only tasks whose title or description contains this text (case-insensitive).</summary>
    [StringLength(TaskItem.TitleMaxLength)]
    public string? Search { get; init; }

    /// <summary>true: only overdue tasks. false: only tasks that are not overdue.</summary>
    public bool? Overdue { get; init; }

    /// <summary>
    /// createdAt, dueDate, priority or title. Prefix with "-" for descending order.
    /// Tasks without a due date always sort last. Defaults to -createdAt.
    /// </summary>
    [RegularExpression(SortPattern, ErrorMessage = "Sort must be createdAt, dueDate, priority or title, optionally prefixed with '-'.")]
    public string? Sort { get; init; }
}

public sealed record TaskResponse(
    int Id,
    int ProjectId,
    string Title,
    string? Description,
    TaskItemStatus Status,
    TaskPriority Priority,
    DateOnly? DueDate,
    bool IsOverdue,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? CompletedAt);

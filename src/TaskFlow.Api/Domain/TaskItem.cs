namespace TaskFlow.Api.Domain;

public enum TaskItemStatus
{
    Todo,
    InProgress,
    Done,
}

// Stored as integers so that sorting by priority orders Low < Medium < High.
public enum TaskPriority
{
    Low,
    Medium,
    High,
}

public sealed class TaskItem
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 2000;

    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public required string Title { get; set; }
    public string? Description { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public DateOnly? DueDate { get; set; }

    public TaskItemStatus Status { get; private set; } = TaskItemStatus.Todo;
    public DateTime? CompletedAt { get; private set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// Changes the status and keeps <see cref="CompletedAt"/> consistent with it:
    /// set when the task becomes Done, cleared when it is reopened.
    /// </summary>
    public void SetStatus(TaskItemStatus status, DateTime utcNow)
    {
        if (status == Status)
        {
            return;
        }

        Status = status;
        CompletedAt = status == TaskItemStatus.Done ? utcNow : null;
    }

    public bool IsOverdue(DateOnly today) =>
        Status != TaskItemStatus.Done && DueDate is { } due && due < today;
}

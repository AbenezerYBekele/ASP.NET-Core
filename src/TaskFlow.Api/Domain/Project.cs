namespace TaskFlow.Api.Domain;

/// <summary>A named group of tasks, owned by exactly one user.</summary>
public sealed class Project
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 1000;

    public int Id { get; set; }
    public required string OwnerId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public List<TaskItem> Tasks { get; } = [];
}

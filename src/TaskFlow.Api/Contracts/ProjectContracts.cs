using System.ComponentModel.DataAnnotations;
using TaskFlow.Api.Domain;

namespace TaskFlow.Api.Contracts;

/// <summary>Body for creating or replacing a project.</summary>
public sealed class ProjectRequest
{
    /// <summary>Unique among your projects, ignoring case.</summary>
    [Required]
    [StringLength(Project.NameMaxLength)]
    public string Name { get; init; } = "";

    [StringLength(Project.DescriptionMaxLength)]
    public string? Description { get; init; }
}

public sealed class ProjectQuery : PagedQuery
{
    /// <summary>Only projects whose name contains this text (case-insensitive).</summary>
    [StringLength(Project.NameMaxLength)]
    public string? Search { get; init; }
}

public sealed record ProjectResponse(
    int Id,
    string Name,
    string? Description,
    int TaskCount,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record ProjectSummaryResponse(
    int ProjectId,
    int Total,
    int Todo,
    int InProgress,
    int Done,
    int Overdue,
    double CompletionRate);

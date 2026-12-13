using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Api.Contracts;

public abstract class PagedQuery
{
    public const int MaxPageSize = 100;

    // Capped so that (Page - 1) * PageSize can never overflow.
    [Range(1, 10_000)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = 20;
}

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

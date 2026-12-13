namespace TaskFlow.Api.Services;

public enum ServiceStatus
{
    Ok,
    NotFound,
    Conflict,
}

/// <summary>The outcome of an operation that can fail in an expected way. Controllers map it to an HTTP status.</summary>
public readonly record struct ServiceResult<T>(ServiceStatus Status, T? Value, string? Error)
{
    public static ServiceResult<T> Ok(T value) => new(ServiceStatus.Ok, value, null);

    public static ServiceResult<T> NotFound() => new(ServiceStatus.NotFound, default, null);

    public static ServiceResult<T> Conflict(string error) => new(ServiceStatus.Conflict, default, error);
}

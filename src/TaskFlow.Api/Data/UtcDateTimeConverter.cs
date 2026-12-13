using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace TaskFlow.Api.Data;

/// <summary>
/// SQLite stores DateTime as text without a time zone, so values come back as DateTimeKind.Unspecified
/// and serialize without the trailing "Z". Everything is written in UTC, so mark it as UTC on the way out.
/// </summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime(),
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

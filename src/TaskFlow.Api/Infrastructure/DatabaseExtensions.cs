using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Data;

namespace TaskFlow.Api.Infrastructure;

public static class DatabaseExtensions
{
    /// <summary>
    /// Applies pending EF Core migrations. Fine for a single instance; with several instances,
    /// run migrations as a deployment step instead (for example with an EF Core migration bundle).
    /// </summary>
    public static async Task MigrateDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
    }
}

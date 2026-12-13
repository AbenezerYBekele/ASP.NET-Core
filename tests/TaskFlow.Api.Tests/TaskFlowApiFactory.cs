using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace TaskFlow.Api.Tests;

/// <summary>
/// Runs the real app in memory: real middleware, auth, EF Core and migrations,
/// against a private in-memory SQLite database and a clock the tests control.
/// </summary>
public class TaskFlowApiFactory : WebApplicationFactory<Program>
{
    /// <summary>Tuesday 10 March 2026, 09:00 UTC. Tests reason about due dates relative to this.</summary>
    public static readonly DateTimeOffset Now = new(2026, 3, 10, 9, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    private readonly string _connectionString =
        $"Data Source=taskflow-tests-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";

    // An in-memory SQLite database lives only while a connection to it is open.
    private readonly SqliteConnection _keepAlive;

    public TaskFlowApiFactory()
    {
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    public FakeTimeProvider Clock { get; } = new(Now);

    protected virtual int PermitLimit => 10_000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:TaskFlow", _connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("RateLimiting:PermitLimit", PermitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:AuthPermitLimit", "10000");

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            // Keep token-encryption keys in memory instead of the user profile.
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _keepAlive.Dispose();
        }
    }
}

/// <summary>Same app with a low per-user rate limit.</summary>
public sealed class RateLimitedApiFactory : TaskFlowApiFactory
{
    public const int Limit = 3;

    protected override int PermitLimit => Limit;
}

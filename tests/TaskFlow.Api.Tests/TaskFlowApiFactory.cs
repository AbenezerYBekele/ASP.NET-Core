using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using TaskFlow.Api.Data;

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

    protected virtual int AuthPermitLimit => 10_000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:TaskFlow", _connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("RateLimiting:PermitLimit", PermitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:AuthPermitLimit", AuthPermitLimit.ToString(CultureInfo.InvariantCulture));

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

/// <summary>Same app behind a trusted reverse proxy at <see cref="ProxyIp"/>, with a low limit on the auth endpoints.</summary>
public sealed class ProxiedApiFactory : TaskFlowApiFactory
{
    public const int AuthLimit = 3;
    public const string ProxyIp = "10.0.0.1";

    /// <summary>Test-only header that sets the address the TCP connection appears to come from.</summary>
    public const string ConnectionIpHeader = "X-Test-Connection-Ip";

    protected override int AuthPermitLimit => AuthLimit;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("ForwardedHeaders:KnownProxies:0", ProxyIp);
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, ConnectionIpFilter>());
    }

    // The in-memory test server has no real connection, so RemoteIpAddress would be null.
    private sealed class ConnectionIpFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                var ip = context.Request.Headers[ConnectionIpHeader].FirstOrDefault() ?? ProxyIp;
                context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}

/// <summary>Same app, with a hook that runs between a service's checks and its database write.</summary>
public sealed class RacingApiFactory : TaskFlowApiFactory
{
    private readonly BeforeSaveInterceptor _interceptor = new();

    /// <summary>Runs <paramref name="action"/> once, just before the next SaveChanges.</summary>
    public void BeforeNextSave(Func<Task> action) => _interceptor.Action = action;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(_interceptor)));
    }

    private sealed class BeforeSaveInterceptor : SaveChangesInterceptor
    {
        public Func<Task>? Action { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            // Cleared first, because the action itself may save changes.
            var action = Action;
            Action = null;
            if (action is not null)
            {
                await action();
            }

            return result;
        }
    }
}

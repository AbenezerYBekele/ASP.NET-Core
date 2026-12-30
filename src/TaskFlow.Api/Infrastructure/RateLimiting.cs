using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace TaskFlow.Api.Infrastructure;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Requests per window for each signed-in user on the projects and tasks API.</summary>
    [Range(1, 100_000)]
    public int PermitLimit { get; init; } = 100;

    /// <summary>
    /// Requests per window on the /api/auth endpoints (slows password guessing): for each client IP,
    /// or for each signed-in user on the account endpoints. Token refresh uses <see cref="PermitLimit"/> instead.
    /// </summary>
    [Range(1, 100_000)]
    public int AuthPermitLimit { get; init; } = 10;

    [Range(1, 3600)]
    public int WindowSeconds { get; init; } = 60;
}

public static class RateLimiting
{
    public const string ApiPolicy = "api";
    public const string AuthPolicy = "auth";

    public static IServiceCollection AddTaskFlowRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // One bucket per user, so one busy client cannot use up everyone else's quota.
            limiter.AddPolicy(ApiPolicy, context =>
            {
                var options = GetOptions(context);
                var key = context.User.Identity?.IsAuthenticated == true
                    ? "user:" + context.User.GetUserId()
                    : "ip:" + context.Connection.RemoteIpAddress;
                return FixedWindow(key, options.PermitLimit, options.WindowSeconds);
            });

            limiter.AddPolicy(AuthPolicy, context =>
            {
                var options = GetOptions(context);

                // Only endpoints that require a signed-in user count per user. Login must always count per IP,
                // or sending a valid token along would give password guessing a fresh quota.
                var requiresUser = context.GetEndpoint()?.Metadata.GetMetadata<IAuthorizeData>() is not null;
                var key = requiresUser
                    ? "user:" + context.User.GetUserId()
                    : "ip:" + context.Connection.RemoteIpAddress;
                return FixedWindow(key, options.AuthPermitLimit, options.WindowSeconds);
            });

            limiter.OnRejected = async (context, ct) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                var problems = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problems.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails =
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests",
                        Detail = "Rate limit exceeded. Wait before retrying (see the Retry-After header).",
                    },
                });
            };
        });

        return services;
    }

    /// <summary>
    /// Applies the strict auth policy to Identity's endpoints, except token refresh: clients refresh in the
    /// background and a refresh token cannot be guessed, so it must not use up the login quota.
    /// </summary>
    public static void RequireAuthRateLimiting(this IEndpointConventionBuilder endpoints) =>
        endpoints.Add(endpoint =>
        {
            var isRefresh = endpoint is RouteEndpointBuilder route
                && route.RoutePattern.RawText?.EndsWith("/refresh", StringComparison.Ordinal) == true;
            endpoint.Metadata.Add(new EnableRateLimitingAttribute(isRefresh ? ApiPolicy : AuthPolicy));
        });

    private static RateLimitingOptions GetOptions(HttpContext context) =>
        context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value;

    private static RateLimitPartition<string> FixedWindow(string key, int permitLimit, int windowSeconds) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromSeconds(windowSeconds),
            QueueLimit = 0,
        });
}

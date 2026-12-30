using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskFlow.Api.Data;
using TaskFlow.Api.Domain;
using TaskFlow.Api.Infrastructure;
using TaskFlow.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Data. Configuration is read when the context is created, so tests can point it at their own database.
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseSqlite(
        services.GetRequiredService<IConfiguration>().GetConnectionString("TaskFlow")
        ?? throw new InvalidOperationException("Connection string 'TaskFlow' is not configured.")));

builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<TaskService>();

// Authentication: ASP.NET Core Identity issues bearer tokens from /api/auth/login.
builder.Services.AddAuthorization();
builder.Services
    .AddIdentityApiEndpoints<AppUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Lockout.MaxFailedAccessAttempts = 5;
    })
    .AddEntityFrameworkStores<AppDbContext>();

// Tokens are encrypted with Data Protection keys. Keep the keys on persistent storage
// (for example a Docker volume), or every restart signs all users out.
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// HTTP API.
builder.Services
    .AddControllers(options =>
    {
        // Request DTOs declare [Required] explicitly. Without this, a body that fails to parse
        // also reports a confusing "The request field is required." error.
        options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new StrictEnumConverter());
        // Report which field was invalid, but not .NET type names from the exception message.
        options.AllowInputFormatterExceptionMessages = false;
    });
builder.Services.AddProblemDetails();
builder.Services.AddTaskFlowForwardedHeaders();
builder.Services.AddTaskFlowRateLimiting(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();
// The OpenAPI generator reads these options, not the controllers' options above. The built-in converter
// makes it list the enum names; without it, the document would claim that enums are integers.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecurityTransformer>();
    options.AddOperationTransformer<BearerSecurityTransformer>();
});

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", defaultValue: false))
{
    await app.MigrateDatabaseAsync();
}

// First, so everything after it sees the client's address and scheme instead of the proxy's.
app.UseForwardedHeaders();

// Unhandled exceptions and empty error responses become RFC 9457 problem details.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "TaskFlow API v1"));
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGroup("/api/auth")
    .WithTags("Auth")
    .MapIdentityApi<AppUser>()
    .RequireAuthRateLimiting();

app.MapControllers().RequireRateLimiting(RateLimiting.ApiPolicy);
app.MapHealthChecks("/health");

app.Run();

// Lets the integration tests start the app with WebApplicationFactory<Program>.
public partial class Program;

using Microsoft.AspNetCore.Identity;

namespace TaskFlow.Api.Domain;

/// <summary>An account. Registration, login and tokens are handled by ASP.NET Core Identity.</summary>
public sealed class AppUser : IdentityUser;

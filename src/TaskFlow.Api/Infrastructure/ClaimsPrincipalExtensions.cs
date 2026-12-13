using System.Security.Claims;

namespace TaskFlow.Api.Infrastructure;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The id of the signed-in user, taken from the validated token. Never from the request body or URL.</summary>
    public static string GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("The authenticated user has no id claim.");
}

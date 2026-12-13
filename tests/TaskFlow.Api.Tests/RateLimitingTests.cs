using System.Net;

namespace TaskFlow.Api.Tests;

public sealed class RateLimitingTests(RateLimitedApiFactory factory) : IClassFixture<RateLimitedApiFactory>
{
    [Fact]
    public async Task Each_user_has_their_own_limit_and_excess_requests_get_429_with_retry_after()
    {
        var busy = await factory.CreateUserClientAsync();
        var other = await factory.CreateUserClientAsync();

        for (var i = 0; i < RateLimitedApiFactory.Limit; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await busy.GetAsync("/api/projects")).StatusCode);
        }

        var rejected = await busy.GetAsync("/api/projects");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(rejected.Headers.RetryAfter);

        // Another user's quota is unaffected.
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync("/api/projects")).StatusCode);
    }
}

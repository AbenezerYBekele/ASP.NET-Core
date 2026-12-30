using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace TaskFlow.Api.Infrastructure;

public static class ForwardedHeadersExtensions
{
    /// <summary>
    /// Lets a trusted reverse proxy report the client's real address and scheme, which per-IP rate limiting needs.
    /// A proxy on the same machine is trusted by default. List others in ForwardedHeaders:KnownProxies (addresses)
    /// or ForwardedHeaders:KnownNetworks (CIDR ranges). Headers from any other sender are ignored, because
    /// a client could forge them to get around the limit.
    /// </summary>
    public static IServiceCollection AddTaskFlowForwardedHeaders(this IServiceCollection services)
    {
        services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var section = configuration.GetSection("ForwardedHeaders");
            var proxies = section.GetSection("KnownProxies").Get<string[]>() ?? [];
            var networks = section.GetSection("KnownNetworks").Get<string[]>() ?? [];

            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

            foreach (var proxy in proxies)
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }

            foreach (var network in networks)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }

            if (proxies.Length + networks.Length > 0)
            {
                // Walk back through a chain of proxies, stopping at the first address that is not trusted.
                options.ForwardLimit = null;
            }
        });

        return services;
    }
}

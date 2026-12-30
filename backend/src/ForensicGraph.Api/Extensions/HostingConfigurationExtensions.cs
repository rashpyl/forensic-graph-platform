using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;

namespace ForensicGraph.Api.Extensions;

/// <summary>
/// Settings for running the API behind a reverse proxy (the Docker setup: nginx terminates
/// TLS and forwards to the API over plain HTTP).
///
/// <para><b><c>ReverseProxy:KnownNetworks</c></b> (comma-separated CIDR, e.g.
/// <c>172.31.250.0/24</c>): <c>X-Forwarded-For</c> and <c>X-Forwarded-Proto</c> are trusted
/// only from these networks (and loopback). The API then sees the client's address, which
/// the login rate limit is keyed by, and the original scheme, so a request that came over
/// HTTPS is HTTPS for the Secure cookies and the HTTPS redirect. Not set: the headers are
/// ignored, so a client cannot fake its address.</para>
///
/// <para><b><c>DataProtection:KeysPath</c></b>: folder for the keys that protect the session
/// and antiforgery cookies. In a container the default location is lost on every restart,
/// which would sign everybody out; a mounted volume keeps the keys.</para>
/// </summary>
internal static class HostingConfigurationExtensions
{
    public static IServiceCollection AddForensicGraphHosting(this IServiceCollection services, IConfiguration configuration)
    {
        var networks = ParseNetworks(configuration["ReverseProxy:KnownNetworks"]);
        if (networks.Count > 0)
        {
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                // One proxy in front of the API: take the last address it appended.
                options.ForwardLimit = 1;
                foreach (var network in networks)
                {
                    options.KnownNetworks.Add(network);
                }
            });
        }

        var keysPath = configuration["DataProtection:KeysPath"];
        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            services.AddDataProtection()
                .SetApplicationName("ForensicGraph")
                .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        return services;
    }

    /// <summary>Uses the forwarded headers when <c>ReverseProxy:KnownNetworks</c> is set. Must run first.</summary>
    public static IApplicationBuilder UseForensicGraphForwardedHeaders(this WebApplication app)
    {
        if (ParseNetworks(app.Configuration["ReverseProxy:KnownNetworks"]).Count > 0)
        {
            app.UseForwardedHeaders();
        }

        return app;
    }

    internal static IReadOnlyList<Microsoft.AspNetCore.HttpOverrides.IPNetwork> ParseNetworks(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        var result = new List<Microsoft.AspNetCore.HttpOverrides.IPNetwork>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var slash = part.IndexOf('/');
            if (slash < 0
                || !IPAddress.TryParse(part[..slash], out var prefix)
                || !int.TryParse(part[(slash + 1)..], out var length))
            {
                throw new InvalidOperationException($"ReverseProxy:KnownNetworks: '{part}' is not a CIDR network such as 172.31.250.0/24.");
            }

            result.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(prefix, length));
        }

        return result;
    }
}

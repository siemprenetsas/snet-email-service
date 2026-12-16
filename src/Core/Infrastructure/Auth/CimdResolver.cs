using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.Extensions.Caching.Hybrid;

namespace Core.Infrastructure.Auth;

internal sealed record ClientMetadata(string Id, string Name, string[] Redirects, bool Refresh);

internal interface IClientMetadataResolver
{
    Task<ClientMetadata> ResolveAsync(string id, CancellationToken ct);
}

// Solo se descarga el documento. Nunca se siguen enlaces, logos ni redirecciones incluidos por el cliente.
internal sealed class CimdResolver(HybridCache cache, TimeProvider clock) : IClientMetadataResolver
{
    private sealed record Cached(ClientMetadata Metadata, DateTimeOffset Until);

    private static readonly System.Net.IPNetwork[] Denied =
    [
        .. new[] { "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "168.63.129.16/32", "169.254.0.0/16",
            "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16",
            "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4",
            "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20" }.Select(System.Net.IPNetwork.Parse),
    ];

    internal static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        return (ip.AddressFamily == AddressFamily.InterNetwork || System.Net.IPNetwork.Parse("2000::/3").Contains(ip)) &&
            !Denied.Any(network => network.Contains(ip));
    }

    internal static bool IsClientUrl(string? id) =>
        id is { Length: <= 1024 } && Uri.TryCreate(id, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.AbsolutePath.Length > 1 && uri.UserInfo.Length == 0 &&
        uri.Fragment.Length == 0 && uri.Query.Length == 0 && !id.Contains('\\') && id == uri.AbsoluteUri;

    public async Task<ClientMetadata> ResolveAsync(string id, CancellationToken ct)
    {
        if (!IsClientUrl(id))
        {
            throw new InvalidDataException();
        }

        string key = "oauth:cimd:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
        var cached = await cache.GetOrCreateAsync<Cached?>(key, _ => ValueTask.FromResult<Cached?>(null),
            new HybridCacheEntryOptions { Flags = HybridCacheEntryFlags.DisableLocalCacheWrite | HybridCacheEntryFlags.DisableDistributedCacheWrite },
            cancellationToken: ct);
        if (cached is not null && cached.Until > clock.GetUtcNow())
        {
            return cached.Metadata;
        }

        return await DownloadAsync(id, key, new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            ConnectCallback = ConnectAsync,
            MaxResponseHeadersLength = 16,
        }, ct);
    }

    internal async Task<ClientMetadata> DownloadAsync(string id, string key, HttpMessageHandler handler, CancellationToken ct)
    {
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(3), MaxResponseContentBufferSize = 65536 };
        using var response = await client.GetAsync(new Uri(id), ct);
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/json")
        {
            throw new InvalidDataException();
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct), new JsonDocumentOptions { MaxDepth = 8 });
        var metadata = Parse(id, doc.RootElement);
        var control = response.Headers.CacheControl;
        if (control is not { NoStore: true } and not { NoCache: true } and not { Private: true })
        {
            var now = clock.GetUtcNow();
            var ttl = (control?.MaxAge ?? response.Content.Headers.Expires - now ?? TimeSpan.FromMinutes(5)) -
                (response.Headers.Age ?? TimeSpan.Zero);
            if (ttl > TimeSpan.Zero)
            {
                ttl = ttl > TimeSpan.FromHours(1) ? TimeSpan.FromHours(1) : ttl;
                await cache.SetAsync(key, new Cached(metadata, now + ttl), new HybridCacheEntryOptions
                { Expiration = ttl, LocalCacheExpiration = ttl }, cancellationToken: ct);
            }
        }

        return metadata;
    }

    internal static ClientMetadata Parse(string id, JsonElement doc)
    {
        if (doc.ValueKind != JsonValueKind.Object ||
            doc.EnumerateObject().GroupBy(p => p.Name, StringComparer.Ordinal).Any(g => g.Count() > 1) ||
            !doc.TryGetProperty("client_id", out var declared) || declared.GetString() != id ||
            !doc.TryGetProperty("client_name", out var name) || string.IsNullOrWhiteSpace(name.GetString()) ||
            name.GetString()!.Length > 150 ||
            (doc.TryGetProperty("token_endpoint_auth_method", out var auth) && auth.GetString() != "none") ||
            !doc.TryGetProperty("redirect_uris", out var urls) || urls.GetArrayLength() is 0 or > 32)
        {
            throw new InvalidDataException();
        }

        var redirects = urls.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray();
        foreach (string value in redirects)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Fragment.Length > 0 ||
                uri.UserInfo.Length > 0 || value.Contains('*') || value.Contains('\\') ||
                (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp &&
                    IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip))))
            {
                throw new InvalidDataException();
            }
        }

        bool refresh = doc.TryGetProperty("grant_types", out var grants) &&
            grants.EnumerateArray().Any(g => g.GetString() == "refresh_token");
        return new ClientMetadata(id, name.GetString()!, redirects, refresh);
    }

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var endpoint = context.DnsEndPoint;
        var ips = await Dns.GetHostAddressesAsync(endpoint.Host, ct);
        if (ips.Length == 0 || !ips.All(IsPublic))
        {
            throw new HttpRequestException("Destino no permitido.");
        }

        // Se conecta a la IP comprobada. El transporte conserva el nombre original para TLS y SNI.
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(ips, endpoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
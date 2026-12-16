using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using Core.Infrastructure.Auth;

namespace UnitTests.Modules.Identity;

public sealed class CimdTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("168.63.129.16")]
    [InlineData("169.254.169.254")]
    [InlineData("10.0.1.1")]
    [InlineData("100.64.1.1")]
    [InlineData("192.168.1.1")]
    [InlineData("172.31.0.1")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("fc00::1")]
    [InlineData("fe80::1")]
    [InlineData("2001:db8::1")]
    public void BlocksNonPublicAddresses(string ip) => CimdResolver.IsPublic(IPAddress.Parse(ip)).ShouldBeFalse();

    private const string Client = "https://example.org/app.json";

    private sealed class Document(HttpStatusCode status, string type, string body, bool noStore = false) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(status)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, type),
            };
            response.Headers.CacheControl = new CacheControlHeaderValue { NoStore = noStore };
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task DownloadRejectsRedirectionWrongContentTypeAndOversizedDocument()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        await using var provider = services.BuildServiceProvider();
        var resolver = new CimdResolver(provider.GetRequiredService<HybridCache>(), TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;
        await Should.ThrowAsync<InvalidDataException>(() => resolver.DownloadAsync(Client, "key",
            new Document(HttpStatusCode.Redirect, "application/json", "{}"), ct));
        await Should.ThrowAsync<InvalidDataException>(() => resolver.DownloadAsync(Client, "key",
            new Document(HttpStatusCode.OK, "text/html", "{}"), ct));
        await Should.ThrowAsync<HttpRequestException>(() => resolver.DownloadAsync(Client, "key",
            new Document(HttpStatusCode.OK, "application/json", new string('a', 65537)), ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DownloadRespectsNoStore(bool noStore)
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        await using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<HybridCache>();
        var resolver = new CimdResolver(cache, TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;
        string json = JsonSerializer.Serialize(new
        {
            client_id = Client,
            client_name = "Agente",
            redirect_uris = new List<string> { "https://example.org/return" }
        });
        string key = "oauth:cimd:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Client)));
        await resolver.DownloadAsync(Client, key, new Document(HttpStatusCode.OK, "application/json", json, noStore), ct);
        if (!noStore)
        {
            (await resolver.ResolveAsync(Client, ct)).Name.ShouldBe("Agente");
        }
        else
        {
            (await cache.GetOrCreateAsync(key, _ => ValueTask.FromResult("vacío"), cancellationToken: ct)).ShouldBe("vacío");
        }
    }

    [Fact]
    public void ValidatesClientAndRedirects()
    {
        const string id = "https://example.org/client.json";
        CimdResolver.IsPublic(IPAddress.Parse("8.8.8.8")).ShouldBeTrue();
        CimdResolver.IsClientUrl(id).ShouldBeTrue();
        CimdResolver.IsClientUrl("http://example.org/client.json").ShouldBeFalse();
        CimdResolver.IsClientUrl("https://example.org").ShouldBeFalse();
        CimdResolver.IsClientUrl("https://user@example.org/client.json").ShouldBeFalse();
        var good = JsonSerializer.SerializeToElement(new
        {
            client_id = id,
            client_name = "Prueba",
            redirect_uris = new List<string> { "https://example.org/callback" }
        });
        CimdResolver.Parse(id, good).Name.ShouldBe("Prueba");
        Should.Throw<InvalidDataException>(() => CimdResolver.Parse(id + "2", good));
        var bad = JsonSerializer.SerializeToElement(new
        {
            client_id = id,
            client_name = "Prueba",
            redirect_uris = new List<string> { "https://example.org/*" }
        });
        Should.Throw<InvalidDataException>(() => CimdResolver.Parse(id, bad));
    }
}
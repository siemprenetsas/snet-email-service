using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Core.Infrastructure.Auth;
using Core.Modules.Identity;

using Core.Modules.Identity.Contracts;
using Core.Modules.Templates.Contracts;
using IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace IntegrationTests.Modules.Identity;

public sealed class OAuthTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string ClientId = "https://agent.example/client.json";
    private const string Redirect = "https://agent.example/callback";
    private const string Resource = "https://localhost:7450/mcp";

    internal sealed class Metadata : IClientMetadataResolver
    {
        public Task<ClientMetadata> ResolveAsync(string id, CancellationToken ct) =>
            Task.FromResult(new ClientMetadata(ClientId, "Agente", [Redirect], true));
    }

    [Theory]
    [InlineData("mcp:read", true)]
    [InlineData("mcp:write", false)]
    public async Task Authorization_ConsentExchangeAndRevocation(string scope, bool canRead)
    {
        var data = new TestData(Factory);
        var id = await data.TenantAsync();
        var member = await data.MemberAsync(id, TenantRole.Viewer);
        await using var server = Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddScoped<IClientMetadataResolver, Metadata>()));
        using var browser = server.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost:7450"), AllowAutoRedirect = false });
        (await browser.PostAsJsonAsync("/api/v1/identity/session", new Login.Request(member.Email, TestData.Password), Ct))
            .EnsureSuccessStatusCode();
        var discovery = await browser.GetFromJsonAsync<JsonElement>("/.well-known/oauth-authorization-server", Ct);
        discovery.GetProperty("client_id_metadata_document_supported").GetBoolean().ShouldBeTrue();
        string verifier = SecureTokens.Generate();
        string challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var request = new Dictionary<string, string?>
        {
            ["client_id"] = ClientId,
            ["response_type"] = "code",
            ["state"] = "example",
            ["resource"] = Resource,
            ["redirect_uri"] = Redirect,
            ["scope"] = scope + " offline_access",
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = challenge,
        };
        foreach (var (field, bad) in new[] { ("code_challenge_method", "plain"), ("resource", "https://other.example/"),
                     ("redirect_uri", Redirect + "/different") })
        {
            var invalid = new Dictionary<string, string?>(request) { [field] = bad };
            var rejected = await browser.GetAsync(QueryHelpers.AddQueryString("/connect/authorize", invalid), Ct);
            rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        var authorize = await browser.GetAsync(QueryHelpers.AddQueryString("/connect/authorize", request), Ct);
        authorize.StatusCode.ShouldBe(HttpStatusCode.Redirect, await authorize.Content.ReadAsStringAsync(Ct));
        string ticket = QueryHelpers.ParseQuery(new Uri(browser.BaseAddress!, authorize.Headers.Location!).Query)["request"].ToString();
        var pending = await browser.GetFromJsonAsync<AuthorizationConsent.Response>("/api/v1/identity/consent/" + ticket, Ct);
        pending!.ClientId.ShouldBe(ClientId);

        // El consentimiento muestra lo que el agente podrá hacer: permisos del Viewer ∩ scopes pedidos.
        pending.Permissions.ShouldBe(canRead ? [IdentityPermissions.IntegrationRead, TemplatesPermissions.Read] : []);
        var stale = await browser.PostAsJsonAsync("/api/v1/identity/consent",
            new AuthorizationConsent.Request(ticket, true, member.UserId, Guid.NewGuid()), Ct);
        stale.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var decision = await browser.PostAsJsonAsync("/api/v1/identity/consent",
            new AuthorizationConsent.Request(ticket, true, member.UserId, id), Ct);
        var continuation = await decision.Content.ReadFromJsonAsync<AuthorizationConsent.Continuation>(Ct);
        (await browser.GetAsync("/api/v1/identity/consent/" + ticket, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var redirect = await browser.GetAsync(continuation!.Url, Ct);
        redirect.StatusCode.ShouldBe(HttpStatusCode.Redirect, await redirect.Content.ReadAsStringAsync(Ct));
        var result = QueryHelpers.ParseQuery(redirect.Headers.Location!.Query);
        result["iss"].ToString().ShouldBe("https://localhost:7450/");
        result["state"].ToString().ShouldBe("example");
        if (!canRead)
        {
            // Sin ningún permiso que habiliten los scopes pedidos, no se crea una conexión inútil.
            result["error"].ToString().ShouldBe("access_denied");
            (await browser.GetFromJsonAsync<ListAuthorizedConnections.Response[]>("/api/v1/identity/connections", Ct))!.ShouldBeEmpty();
            return;
        }

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = ClientId,
            ["redirect_uri"] = Redirect,
            ["code"] = result["code"].ToString(),
            ["code_verifier"] = verifier,
            ["resource"] = Resource,
        });
        var token = await browser.PostAsync("/connect/token", form, Ct);
        token.StatusCode.ShouldBe(HttpStatusCode.OK, await token.Content.ReadAsStringAsync(Ct));
        var payload = await token.Content.ReadFromJsonAsync<JsonElement>(Ct);
        payload.GetProperty("expires_in").GetInt32().ShouldBeInRange(890, 900);
        string refresh = payload.GetProperty("refresh_token").GetString()!;
        using var agent = server.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = browser.BaseAddress! });
        agent.DefaultRequestHeaders.Authorization = new("Bearer", payload.GetProperty("access_token").GetString());
        await using var transport = new ModelContextProtocol.Client.HttpClientTransport(new ModelContextProtocol.Client.HttpClientTransportOptions
        {
            Endpoint = new Uri(agent.BaseAddress!, "/mcp"),
            TransportMode = ModelContextProtocol.Client.HttpTransportMode.StreamableHttp,
        }, agent, ownsHttpClient: false);
        await using var mcp = await ModelContextProtocol.Client.McpClient.CreateAsync(transport, cancellationToken: Ct);
        var tools = await mcp.ListToolsAsync(cancellationToken: Ct);
        tools.Any(t => t.Name == "get_integration_identity").ShouldBe(canRead);
        using var firstRenewal = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = ClientId,
            ["refresh_token"] = refresh,
            ["resource"] = Resource,
        });
        var rotated = await browser.PostAsync("/connect/token", firstRenewal, Ct);
        rotated.StatusCode.ShouldBe(HttpStatusCode.OK);
        string renewed = (await rotated.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("refresh_token").GetString()!;
        renewed.ShouldNotBe(refresh);
        refresh = renewed;
        var grants = await browser.GetFromJsonAsync<ListAuthorizedConnections.Response[]>("/api/v1/identity/connections", Ct);
        var connection = grants!.Single();
        var otherMember = await data.MemberAsync(id, TenantRole.Admin);
        (await otherMember.Client.GetFromJsonAsync<ListAuthorizedConnections.Response[]>("/api/v1/identity/connections", Ct))!.ShouldBeEmpty();
        (await otherMember.Client.DeleteAsync($"/api/v1/identity/connections/{connection.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await browser.DeleteAsync($"/api/v1/identity/connections/{connection.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await agent.GetAsync("/mcp", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var renew = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = ClientId,
            ["refresh_token"] = refresh,
            ["resource"] = Resource,
        });
        (await browser.PostAsync("/connect/token", renew, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
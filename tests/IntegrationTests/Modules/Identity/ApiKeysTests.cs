using System.Net;
using System.Net.Http.Json;

using Core.Modules.Identity;
using Core.Modules.Identity.Contracts;

using IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

using ModelContextProtocol.Client;

namespace IntegrationTests.Modules.Identity;

public sealed class ApiKeysTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Keys = "/api/v1/identity/api-keys";
    private const string Integration = "/api/v1/identity/integration";
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Key_ExposesOnlyIntegrationAndCanBeRevoked()
    {
        Guid tenant = await _data.TenantAsync();
        var admin = await _data.MemberAsync(tenant, TenantRole.Admin);
        var other = await _data.MemberAsync(await _data.TenantAsync("B"), TenantRole.Admin);
        var viewer = await _data.MemberAsync(tenant, TenantRole.Viewer);
        var input = new CreateApiKey.Request("ERP", [IdentityPermissions.IntegrationRead], null);
        (await viewer.Client.PostAsJsonAsync(Keys, input, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.Client.PostAsJsonAsync(Keys, input with { Permissions = [IdentityPermissions.ApiKeysManage] }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var response = await admin.Client.PostAsJsonAsync(Keys, input, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var key = (await response.Content.ReadFromJsonAsync<CreateApiKey.Response>(Ct))!;
        (await admin.Client.GetStringAsync(Keys, Ct)).ShouldNotContain(key.Secret);
        (await other.Client.DeleteAsync($"{Keys}/{key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.Client.GetAsync(Integration, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        Client.DefaultRequestHeaders.Authorization = new("Bearer", key.Secret);
        var actor = await Client.GetFromJsonAsync<GetIntegrationIdentity.Response>(Integration, Ct);
        actor!.TenantId.ShouldBe(tenant);
        actor.Permissions.ShouldBe(input.Permissions);
        await using var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(Client.BaseAddress!, "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
        }, Client, ownsHttpClient: false);
        await using var mcp = await McpClient.CreateAsync(transport, cancellationToken: Ct);
        var tools = await mcp.ListToolsAsync(cancellationToken: Ct);
        tools.Single().Name.ShouldBe("get_integration_identity");
        var result = await mcp.CallToolAsync("get_integration_identity", cancellationToken: Ct);
        result.IsError.ShouldNotBe(true);
        result.StructuredContent!.Value.GetProperty("tenantId").GetGuid().ShouldBe(tenant);
        (await Client.GetAsync(Keys, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await admin.Client.DeleteAsync($"{Keys}/{key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Client.GetAsync(Integration, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Key_IsTenantOwnedAndExpiresIndependentlyOfCreator()
    {
        var tenant = await _data.TenantAsync();
        var admin = await _data.MemberAsync(tenant, TenantRole.Admin);
        var replacement = await _data.MemberAsync(tenant, TenantRole.Admin);
        var response = await admin.Client.PostAsJsonAsync(Keys,
            new CreateApiKey.Request("Temporal", [IdentityPermissions.IntegrationRead], Factory.Clock.GetUtcNow().AddMinutes(5)), Ct);
        var key = await response.Content.ReadFromJsonAsync<CreateApiKey.Response>(Ct);
        Client.DefaultRequestHeaders.Authorization = new("Bearer", key!.Secret);
        (await replacement.Client.DeleteAsync($"/api/v1/identity/members/{admin.MembershipId}", Ct)).EnsureSuccessStatusCode();
        (await Client.GetAsync(Integration, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        Factory.Clock.Advance(TimeSpan.FromMinutes(6));
        (await Client.GetAsync(Integration, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        replacement.Client.DefaultRequestHeaders.Authorization = new("Bearer", "invalid");
        (await replacement.Client.GetAsync(Keys, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Key_LimitsAreSharedByHostsAndIsolatedByCredential()
    {
        var admin = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Admin);
        var input = new CreateApiKey.Request("ERP", [IdentityPermissions.IntegrationRead], null);
        async Task<string> IssueAsync()
        {
            var created = await admin.Client.PostAsJsonAsync(Keys, input, Ct);
            return (await created.Content.ReadFromJsonAsync<CreateApiKey.Response>(Ct))!.Secret;
        }

        await using var limited = Factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:Api:PermitLimit", "1"));
        using var second = limited.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = Client.BaseAddress! });
        string key = await IssueAsync();
        Client.DefaultRequestHeaders.Authorization = new("Bearer", key);
        (await Client.GetAsync(Integration, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        second.DefaultRequestHeaders.Authorization = new("Bearer", key);
        var rejected = await second.GetAsync(Integration, Ct);
        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        rejected.Headers.RetryAfter!.Delta.ShouldNotBeNull();
        second.DefaultRequestHeaders.Authorization = new("Bearer", await IssueAsync());
        (await second.GetAsync(Integration, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task PublicDocument_ExcludesAdministration()
    {
        string document = await Client.GetStringAsync("/public/openapi/public.json", Ct);
        document.ShouldContain(Integration);
        document.ShouldNotContain(Keys);
    }
}
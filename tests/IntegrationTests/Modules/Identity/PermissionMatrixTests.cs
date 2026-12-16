using System.Net;
using System.Net.Http.Json;
using Core.Modules.Identity;
using Core.Modules.Tenants;
using IntegrationTests.Infrastructure;

namespace IntegrationTests.Modules.Identity;

// Cada endpoint protegido responde 403 a quien no tiene el permiso y 401 sin sesión.
public sealed class PermissionMatrixTests(ApiFactory factory) : IntegrationTest(factory)
{
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Viewer_CannotReadInviteOrManageMembers()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);
        Member viewer = await _data.MemberAsync(tenantId, TenantRole.Viewer);

        (await viewer.Client.GetAsync("/api/v1/identity/members", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.GetAsync("/api/v1/identity/invitations", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.PostAsJsonAsync("/api/v1/identity/invitations", new InviteMember.Request("x@example.com", "Viewer"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.PutAsJsonAsync($"/api/v1/identity/members/{admin.MembershipId}/role", new ChangeMemberRole.Request("Viewer"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.DeleteAsync($"/api/v1/identity/members/{admin.MembershipId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Editor_CanReadButNotInviteOrManage()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);
        Member editor = await _data.MemberAsync(tenantId, TenantRole.Editor);

        (await editor.Client.GetAsync("/api/v1/identity/members", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await editor.Client.PostAsJsonAsync("/api/v1/identity/invitations", new InviteMember.Request("x@example.com", "Viewer"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await editor.Client.DeleteAsync($"/api/v1/identity/members/{admin.MembershipId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TenantMember_CannotUsePlatformEndpoints()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);

        (await admin.Client.GetAsync("/api/v1/tenants", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.Client.PostAsJsonAsync("/api/v1/tenants", new CreateTenant.Request("Otro", Guid.NewGuid(), "a@example.com"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.Client.PostAsJsonAsync("/api/v1/identity/impersonation", new StartImpersonation.Request(tenantId, "Revisión de soporte", 10), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SuperAdmin_WithoutTenant_HasNoTenantPermissions()
    {
        (_, HttpClient superAdmin) = await _data.SuperAdminAsync();

        (await superAdmin.GetAsync("/api/v1/identity/members", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await superAdmin.GetAsync("/api/v1/tenants", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/api/v1/identity/members")]
    [InlineData("/api/v1/identity/invitations")]
    [InlineData("/api/v1/tenants")]
    [InlineData("/api/v1/tenants/plans")]
    public async Task Anonymous_Returns401(string url)
    {
        (await Client.GetAsync(url, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}

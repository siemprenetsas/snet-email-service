using System.Net;
using System.Net.Http.Json;
using Core.Modules.Audit;
using Core.Modules.Identity;
using Core.Modules.Identity.Contracts;
using Core.Modules.Identity.Sessions;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IntegrationTests.Modules.Identity;

public sealed class SessionTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Session = "/api/v1/identity/session";
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Session_WithoutUsers_IsAnonymousAndRequiresSetup()
    {
        var session = await Client.GetFromJsonAsync<SessionResponse>(Session, Ct);

        session!.IsAuthenticated.ShouldBeFalse();
        session.SetupRequired.ShouldBeTrue();
    }

    [Fact]
    public async Task Login_WithSingleMembership_EntersThatTenantWithRolePermissions()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);

        var session = await admin.Client.GetFromJsonAsync<SessionResponse>(Session, Ct);

        session!.IsAuthenticated.ShouldBeTrue();
        session.Tenant!.Id.ShouldBe(tenantId);
        session.Tenant.Role.ShouldBe("Admin");
        session.Permissions.ShouldContain(IdentityPermissions.MembersManage);
        session.Memberships.ShouldHaveSingleItem().TenantName.ShouldBe("Acme");
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401AndAuditsTheFailure()
    {
        Guid userId = await _data.UserAsync("ana@example.com");

        var response = await Client.PostAsJsonAsync(Session, new Login.Request("ana@example.com", "incorrecta-123456"), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "identity.login.invalid_credentials");
        await using var db = Factory.CreateDbContext();
        (await db.Set<AuditEntry>().AnyAsync(a => a.Action == "security.login.failed" && a.UserId == userId, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task Login_WithUnknownEmail_Returns401WithoutRevealingIt()
    {
        var response = await Client.PostAsJsonAsync(Session, new Login.Request("nadie@example.com", "lo-que-sea-123"), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "identity.login.invalid_credentials");
    }

    [Fact]
    public async Task Login_AfterFiveFailures_LocksTheAccount()
    {
        await _data.UserAsync("bloq@example.com");
        for (int i = 0; i < 5; i++)
        {
            await Client.PostAsJsonAsync(Session, new Login.Request("bloq@example.com", "incorrecta-123456"), Ct);
        }

        var response = await Client.PostAsJsonAsync(Session, new Login.Request("bloq@example.com", TestData.Password), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "identity.login.locked_out");
        await using var db = Factory.CreateDbContext();
        (await db.Set<AuditEntry>().AnyAsync(a => a.Action == "security.login.locked_out", Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task Logout_EndsTheSession()
    {
        Guid tenantId = await _data.TenantAsync();
        Member member = await _data.MemberAsync(tenantId, TenantRole.Viewer);

        (await member.Client.DeleteAsync(Session, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var session = await member.Client.GetFromJsonAsync<SessionResponse>(Session, Ct);
        session!.IsAuthenticated.ShouldBeFalse();
    }

    [Fact]
    public async Task SwitchTenant_ToTenantWithMembership_ChangesTheActiveTenant()
    {
        Guid first = await _data.TenantAsync("Primero");
        Guid second = await _data.TenantAsync("Segundo");
        Guid userId = await _data.UserAsync("multi@example.com");
        await _data.MembershipAsync(first, userId, TenantRole.Admin);
        await _data.MembershipAsync(second, userId, TenantRole.Viewer);
        HttpClient client = await _data.LoginAsync("multi@example.com");

        var before = await client.GetFromJsonAsync<SessionResponse>(Session, Ct);
        before!.Tenant.ShouldBeNull("con varias membresías la SPA pide elegir");

        var response = await client.PutAsJsonAsync($"{Session}/tenant", new SwitchTenant.Request(second), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var after = await response.Content.ReadFromJsonAsync<SessionResponse>(Ct);
        after!.Tenant!.Id.ShouldBe(second);
        after.Tenant.Role.ShouldBe("Viewer");
        after.Permissions.ShouldNotContain(IdentityPermissions.MembersRead);
    }

    [Fact]
    public async Task SwitchTenant_ToTenantWithoutMembership_Returns403()
    {
        Guid mine = await _data.TenantAsync("Mío");
        Guid other = await _data.TenantAsync("Ajeno");
        Member member = await _data.MemberAsync(mine, TenantRole.Admin);

        var response = await member.Client.PutAsJsonAsync($"{Session}/tenant", new SwitchTenant.Request(other), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "identity.membership.not_a_member");
    }

    [Fact]
    public async Task ChangedRole_AppliesAfterTheRevalidationInterval()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);
        Member editor = await _data.MemberAsync(tenantId, TenantRole.Editor);
        (await editor.Client.GetAsync("/api/v1/identity/members", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var changed = await admin.Client.PutAsJsonAsync(
            $"/api/v1/identity/members/{editor.MembershipId}/role", new ChangeMemberRole.Request("Viewer"), Ct);
        changed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Factory.Clock.Advance(SessionValidation.Interval + TimeSpan.FromSeconds(1));

        (await editor.Client.GetAsync("/api/v1/identity/members", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}

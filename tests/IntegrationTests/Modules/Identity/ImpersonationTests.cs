using System.Net;
using System.Net.Http.Json;
using Core.Modules.Audit;
using Core.Modules.Identity;
using Core.Modules.Identity.Sessions;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IntegrationTests.Modules.Identity;

public sealed class ImpersonationTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Impersonation = "/api/v1/identity/impersonation";
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Start_GivesAdminPermissionsInTheTenantAndAuditsTheImpersonator()
    {
        Guid tenantId = await _data.TenantAsync();
        (Guid superAdminId, HttpClient superAdmin) = await _data.SuperAdminAsync();
        Member viewer = await _data.MemberAsync(tenantId, TenantRole.Viewer);

        var started = await superAdmin.PostAsJsonAsync(
            Impersonation, new StartImpersonation.Request(tenantId, "Ticket de soporte 1234", 30), Ct);

        started.StatusCode.ShouldBe(HttpStatusCode.OK);
        var session = await started.Content.ReadFromJsonAsync<SessionResponse>(Ct);
        session!.Impersonation!.TenantId.ShouldBe(tenantId);
        session.Tenant!.Role.ShouldBe("Admin");
        (await superAdmin.GetAsync("/api/v1/identity/api-keys", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await superAdmin.GetAsync("/api/v1/identity/connections", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var changed = await superAdmin.PutAsJsonAsync(
            $"/api/v1/identity/members/{viewer.MembershipId}/role", new ChangeMemberRole.Request("Editor"), Ct);
        changed.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using var db = Factory.CreateDbContext();
        var entries = await db.Set<AuditEntry>().Where(a => a.TenantId == tenantId).ToListAsync(Ct);
        entries.ShouldContain(a => a.Action == "security.impersonation.started" && a.UserId == superAdminId);
        entries.ShouldContain(a => a.Action == "security.membership.role_changed" && a.ImpersonatorId == superAdminId);
    }

    [Fact]
    public async Task Session_AfterExpiry_ReturnsToThePlatformSession()
    {
        Guid tenantId = await _data.TenantAsync();
        (_, HttpClient superAdmin) = await _data.SuperAdminAsync();
        await superAdmin.PostAsJsonAsync(Impersonation, new StartImpersonation.Request(tenantId, "Ticket de soporte 1234", 5), Ct);

        Factory.Clock.Advance(TimeSpan.FromMinutes(6));

        (await superAdmin.GetAsync("/api/v1/identity/members", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var session = await superAdmin.GetFromJsonAsync<SessionResponse>("/api/v1/identity/session", Ct);
        session!.Impersonation.ShouldBeNull();
        session.Tenant.ShouldBeNull();
    }

    [Fact]
    public async Task End_ReturnsToThePlatformSessionAndIsAudited()
    {
        Guid tenantId = await _data.TenantAsync();
        (Guid superAdminId, HttpClient superAdmin) = await _data.SuperAdminAsync();
        await superAdmin.PostAsJsonAsync(Impersonation, new StartImpersonation.Request(tenantId, "Ticket de soporte 1234", 30), Ct);

        var ended = await superAdmin.DeleteAsync(Impersonation, Ct);

        ended.StatusCode.ShouldBe(HttpStatusCode.OK);
        var session = await ended.Content.ReadFromJsonAsync<SessionResponse>(Ct);
        session!.Impersonation.ShouldBeNull();
        await using var db = Factory.CreateDbContext();
        (await db.Set<AuditEntry>().AnyAsync(a => a.Action == "security.impersonation.ended" && a.ImpersonatorId == superAdminId, Ct))
            .ShouldBeTrue();
    }

    [Fact]
    public async Task Start_WithShortReason_Returns400()
    {
        Guid tenantId = await _data.TenantAsync();
        (_, HttpClient superAdmin) = await _data.SuperAdminAsync();

        var response = await superAdmin.PostAsJsonAsync(Impersonation, new StartImpersonation.Request(tenantId, "corto", 30), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}

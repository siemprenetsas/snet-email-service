using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Core.Modules.Audit;
using Core.Modules.Identity;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IntegrationTests.Modules.Identity;

public sealed class MembersTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Members = "/api/v1/identity/members";
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task List_ReturnsOnlyMembersOfTheActiveTenant()
    {
        Guid acme = await _data.TenantAsync("Acme");
        Guid globex = await _data.TenantAsync("Globex");
        Member admin = await _data.MemberAsync(acme, TenantRole.Admin);
        await _data.MemberAsync(acme, TenantRole.Viewer);
        await _data.MemberAsync(globex, TenantRole.Admin);

        var members = await admin.Client.GetFromJsonAsync<List<ListMembers.Item>>(Members, Ct);

        members!.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ChangeRole_RecordsSecurityEventAndEntityChange()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);
        Member viewer = await _data.MemberAsync(tenantId, TenantRole.Viewer);

        var response = await admin.Client.PutAsJsonAsync($"{Members}/{viewer.MembershipId}/role", new ChangeMemberRole.Request("Editor"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using var db = Factory.CreateDbContext();
        var entries = await db.Set<AuditEntry>().Where(a => a.TenantId == tenantId).ToListAsync(Ct);
        entries.ShouldContain(a => a.Action == "security.membership.role_changed" && a.UserId == admin.UserId);
        AuditEntry change = entries.Single(a => a.Action == "entity.membership.updated" && a.EntityId == viewer.MembershipId);
        // jsonb normaliza el texto (espacios, orden de claves): se compara el documento, no la cadena.
        using var data = JsonDocument.Parse(change.Data!);
        JsonElement role = data.RootElement.GetProperty("Role");
        role.GetProperty("before").GetString().ShouldBe("Viewer");
        role.GetProperty("after").GetString().ShouldBe("Editor");
    }

    [Fact]
    public async Task ChangeRole_OfTheLastAdmin_Returns409()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);

        var response = await admin.Client.PutAsJsonAsync($"{Members}/{admin.MembershipId}/role", new ChangeMemberRole.Request("Viewer"), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "identity.membership.last_admin");
    }

    [Fact]
    public async Task ChangeRole_WithInvalidRole_Returns400()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);

        var response = await admin.Client.PutAsJsonAsync($"{Members}/{admin.MembershipId}/role", new ChangeMemberRole.Request("Owner"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Remove_Member_Returns204AndDeletesTheMembership()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);
        Member viewer = await _data.MemberAsync(tenantId, TenantRole.Viewer);

        (await admin.Client.DeleteAsync($"{Members}/{viewer.MembershipId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using var db = Factory.CreateDbContext(tenantId);
        (await db.Set<Membership>().AnyAsync(m => m.Id == viewer.MembershipId, Ct)).ShouldBeFalse();
    }

    // Aislamiento: un recurso de otro tenant responde 404, nunca 403 (no revela que existe).
    [Fact]
    public async Task ChangeRole_OfMemberOfAnotherTenant_Returns404()
    {
        Guid acme = await _data.TenantAsync("Acme");
        Guid globex = await _data.TenantAsync("Globex");
        Member acmeAdmin = await _data.MemberAsync(acme, TenantRole.Admin);
        Member globexViewer = await _data.MemberAsync(globex, TenantRole.Viewer);

        var response = await acmeAdmin.Client.PutAsJsonAsync(
            $"{Members}/{globexViewer.MembershipId}/role", new ChangeMemberRole.Request("Admin"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Remove_MemberOfAnotherTenant_Returns404()
    {
        Guid acme = await _data.TenantAsync("Acme");
        Guid globex = await _data.TenantAsync("Globex");
        Member acmeAdmin = await _data.MemberAsync(acme, TenantRole.Admin);
        Member globexAdmin = await _data.MemberAsync(globex, TenantRole.Admin);

        var response = await acmeAdmin.Client.DeleteAsync($"{Members}/{globexAdmin.MembershipId}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}

using System.Net;
using System.Net.Http.Json;
using Core.Infrastructure.Email;
using Core.Modules.Audit;
using Core.Modules.Tenants;
using Core.Shared.Pagination;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace IntegrationTests.Modules.Tenants;

public sealed class TenantsTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Tenants = "/api/v1/tenants";
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Create_InvitesTheFirstAdminByEmailAndIsAudited()
    {
        (_, HttpClient superAdmin) = await _data.SuperAdminAsync();
        var plans = await superAdmin.GetFromJsonAsync<List<ListPlans.Item>>($"{Tenants}/plans", Ct);

        var response = await superAdmin.PostAsJsonAsync(Tenants, new CreateTenant.Request("Initech", plans![0].Id, "jefa@initech.com"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<CreateTenant.Response>(Ct);
        OutgoingEmail email = await Factory.Emails.WaitForAsync("jefa@initech.com", Ct);
        email.Subject.ShouldContain("Initech");
        FakeEmailSender.FragmentValue(email, "token").ShouldNotBeNullOrWhiteSpace();

        await using var db = Factory.CreateDbContext();
        (await db.Set<AuditEntry>().AnyAsync(a => a.Action == "tenants.tenant.created" && a.EntityId == created!.Id, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task Create_WithDuplicateName_Returns409()
    {
        (_, HttpClient superAdmin) = await _data.SuperAdminAsync();
        await _data.TenantAsync("Repetido");
        var plans = await superAdmin.GetFromJsonAsync<List<ListPlans.Item>>($"{Tenants}/plans", Ct);

        var response = await superAdmin.PostAsJsonAsync(Tenants, new CreateTenant.Request("Repetido", plans![0].Id, "a@example.com"), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "tenants.tenant.name_taken");
    }

    [Fact]
    public async Task Create_WithInvalidEmail_Returns400WithField()
    {
        (_, HttpClient superAdmin) = await _data.SuperAdminAsync();

        var response = await superAdmin.PostAsJsonAsync(Tenants, new CreateTenant.Request("Nuevo", Guid.NewGuid(), "no-es-correo"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("adminEmail");
    }

    [Fact]
    public async Task List_ReturnsTenantsWithTheirPlan()
    {
        (_, HttpClient superAdmin) = await _data.SuperAdminAsync();
        await _data.TenantAsync("Uno");
        await _data.TenantAsync("Dos");

        var page = await superAdmin.GetFromJsonAsync<CursorPage<ListTenants.Item>>(Tenants, Ct);

        page!.Items.Select(t => t.Name).ShouldBe(["Dos", "Uno"]);
        page.Items.ShouldAllBe(t => t.PlanName == "Básico" && t.Status == "Active");
    }
}

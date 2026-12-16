using System.Net.Http.Json;
using Core.Infrastructure.Persistence;
using Core.Modules.Identity;
using Core.Modules.Tenants;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IntegrationTests.Infrastructure;

// Datos de prueba sembrados con los servicios reales del host (Identity, interceptores) y clientes con sesión.
internal sealed class TestData(ApiFactory factory)
{
    public const string Password = "Contrasena-Segura-123";

    public async Task<Guid> TenantAsync(string name = "Acme")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Plan plan = await db.Set<Plan>().FirstAsync(p => p.Code == Plan.BasicCode);
        Tenant tenant = Tenant.Create(name, plan.Id).Value;
        db.Set<Tenant>().Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    public async Task<Guid> UserAsync(string email, PlatformRole platformRole = PlatformRole.None, string displayName = "Persona de prueba")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = User.Create(email, displayName, platformRole, factory.Clock.GetUtcNow());
        IdentityResult result = await users.CreateAsync(user, Password);
        result.Succeeded.ShouldBeTrue(string.Join(", ", result.Errors.Select(e => e.Description)));
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().SaveChangesAsync();
        return user.Id;
    }

    public async Task<Guid> MembershipAsync(Guid tenantId, Guid userId, TenantRole role)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var membership = Membership.Create(tenantId, userId, role);
        db.Set<Membership>().Add(membership);
        await db.SaveChangesAsync();
        return membership.Id;
    }

    // Usuario nuevo, miembro del tenant con el rol dado, con sesión iniciada (entra directo a su único tenant).
    public async Task<Member> MemberAsync(Guid tenantId, TenantRole role, string? email = null)
    {
        email ??= $"{role.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}@example.com";
        Guid userId = await UserAsync(email);
        Guid membershipId = await MembershipAsync(tenantId, userId, role);
        return new Member(userId, membershipId, email, await LoginAsync(email));
    }

    public async Task<(Guid UserId, HttpClient Client)> SuperAdminAsync(string email = "root@example.com")
    {
        Guid userId = await UserAsync(email, PlatformRole.SuperAdmin, "Administrador de plataforma");
        return (userId, await LoginAsync(email));
    }

    public async Task<HttpClient> LoginAsync(string email, string password = Password)
    {
        HttpClient client = factory.CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/identity/session", new Login.Request(email, password));
        response.EnsureSuccessStatusCode();
        return client;
    }
}

internal sealed record Member(Guid UserId, Guid MembershipId, string Email, HttpClient Client);

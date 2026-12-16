using System.Security.Claims;
using Core.Infrastructure.Persistence;
using Core.Modules.Tenants.Contracts;
using Core.Shared.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Core.Modules.Identity.Sessions;

// Construye SessionResponse a partir del principal de la cookie (el actual o el recién emitido).
internal sealed class SessionReader(
    AppDbContext db,
    UserManager<User> userManager,
    PlatformQueries platform,
    ITenantsApi tenants)
{
    public async Task<SessionResponse> ReadAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        User? user = principal.Identity?.IsAuthenticated == true ? await userManager.GetUserAsync(principal) : null;
        if (user is null)
        {
            bool setupRequired = !await db.Set<User>().AnyAsync(u => u.PlatformRole == PlatformRole.SuperAdmin, cancellationToken);
            return new SessionResponse(false, setupRequired, null, null, [], [], null);
        }

        List<Membership> memberships = await platform.MembershipsOfUserAsync(user.Id, cancellationToken);
        (Guid? tenantId, ImpersonationGrant? impersonation) = SessionClaims.ReadSelection(principal);
        Guid? activeTenantId = impersonation?.TenantId ?? tenantId;

        Guid[] tenantIds = [.. memberships.Select(m => m.TenantId).Append(activeTenantId ?? Guid.Empty).Distinct()];
        IReadOnlyDictionary<Guid, TenantInfo> names = await tenants.GetManyAsync(tenantIds, cancellationToken);

        SessionTenant? tenant = null;
        if (activeTenantId is Guid active && names.TryGetValue(active, out TenantInfo? info))
        {
            string role = impersonation is not null
                ? nameof(TenantRole.Admin)
                : memberships.FirstOrDefault(m => m.TenantId == active)?.Role.ToString() ?? nameof(TenantRole.Viewer);
            tenant = new SessionTenant(active, info.Name, role);
        }

        return new SessionResponse(
            true,
            false,
            new SessionUser(user.Id, user.Email!, user.DisplayName, user.IsSuperAdmin),
            tenant,
            [.. principal.FindAll(AppClaimTypes.Permission).Select(c => c.Value)],
            [.. memberships
                .Where(m => names.TryGetValue(m.TenantId, out TenantInfo? t) && t.IsActive)
                .Select(m => new SessionMembership(m.TenantId, names[m.TenantId].Name, m.Role.ToString()))
                .OrderBy(m => m.TenantName, StringComparer.CurrentCulture)],
            impersonation is not null && tenant is not null
                ? new SessionImpersonation(tenant.Id, tenant.Name, impersonation.ExpiresAt)
                : null);
    }
}

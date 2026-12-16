using System.Globalization;
using System.Security.Claims;
using Core.Modules.Identity.Contracts;
using Core.Modules.Tenants.Contracts;
using Core.Shared.Security;

namespace Core.Modules.Identity.Sessions;

// Suplantación activa: el SuperAdmin opera el tenant con permisos de Admin hasta ExpiresAt.
internal sealed record ImpersonationGrant(Guid TenantId, DateTimeOffset ExpiresAt);

// Tenant y suplantación elegidos para la sesión que se va a emitir (scoped). La leen la fábrica de claims al
// iniciar sesión y SessionValidation al revalidar la cookie.
internal sealed class SessionSelection
{
    public Guid? TenantId { get; set; }

    public ImpersonationGrant? Impersonation { get; set; }
}

// Claims de la sesión: tenant activo, permisos efectivos (rol de plataforma + rol en el tenant) y suplantación.
// Solo emite el tenant si la membresía existe y el tenant está activo (o si la suplantación sigue vigente).
internal sealed class SessionClaims(PlatformQueries platform, ITenantsApi tenants, TimeProvider clock)
{
    public static readonly string[] ManagedClaimTypes =
        [AppClaimTypes.TenantId, AppClaimTypes.Permission, AppClaimTypes.ImpersonatorId, AppClaimTypes.ImpersonationExpiresAt];

    public async Task<List<Claim>> BuildAsync(
        User user,
        Guid? tenantId,
        ImpersonationGrant? impersonation,
        CancellationToken cancellationToken)
    {
        var claims = new List<Claim>();
        var permissions = new HashSet<string>(RolePermissions.For(user.PlatformRole), StringComparer.Ordinal);

        if (impersonation is not null
            && user.IsSuperAdmin
            && impersonation.ExpiresAt > clock.GetUtcNow()
            && (await tenants.GetAsync(impersonation.TenantId, cancellationToken))?.IsActive == true)
        {
            claims.Add(new Claim(AppClaimTypes.TenantId, impersonation.TenantId.ToString()));
            claims.Add(new Claim(AppClaimTypes.ImpersonatorId, user.Id.ToString()));
            claims.Add(new Claim(
                AppClaimTypes.ImpersonationExpiresAt,
                impersonation.ExpiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
            // Las credenciales persistentes requieren una membresía real, incluso durante una sesión de soporte.
            permissions.UnionWith(RolePermissions.For(TenantRole.Admin));
            permissions.ExceptWith([IdentityPermissions.ApiKeysManage, IdentityPermissions.ConnectionsManage, IdentityPermissions.IntegrationRead]);
        }
        else if (tenantId is Guid selected)
        {
            Membership? membership = await platform.MembershipAsync(user.Id, selected, cancellationToken);
            if (membership is not null && (await tenants.GetAsync(selected, cancellationToken))?.IsActive == true)
            {
                claims.Add(new Claim(AppClaimTypes.TenantId, selected.ToString()));
                permissions.UnionWith(RolePermissions.For(membership.Role));
            }
        }

        claims.AddRange(permissions.Order(StringComparer.Ordinal).Select(p => new Claim(AppClaimTypes.Permission, p)));
        return claims;
    }

    // Lo que la cookie actual dice sobre el tenant y la suplantación (para conservarlo al revalidar).
    public static (Guid? TenantId, ImpersonationGrant? Impersonation) ReadSelection(ClaimsPrincipal principal)
    {
        Guid? tenantId = Guid.TryParse(principal.FindFirstValue(AppClaimTypes.TenantId), out Guid t) ? t : null;
        if (tenantId is Guid tenant
            && principal.HasClaim(c => c.Type == AppClaimTypes.ImpersonatorId)
            && long.TryParse(principal.FindFirstValue(AppClaimTypes.ImpersonationExpiresAt), CultureInfo.InvariantCulture, out long expires))
        {
            return (null, new ImpersonationGrant(tenant, DateTimeOffset.FromUnixTimeSeconds(expires)));
        }

        return (tenantId, null);
    }
}

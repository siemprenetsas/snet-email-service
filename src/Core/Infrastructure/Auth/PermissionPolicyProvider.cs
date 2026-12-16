using Core.Shared.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Core.Infrastructure.Auth;

// Una policy por permiso ("<module>.<acción>"): exige sesión y el claim `permission` con ese valor
// (ver skill `authorization`). Los demás nombres siguen el proveedor por defecto.
internal sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        AuthorizationPolicy? policy = await base.GetPolicyAsync(policyName);
        if (policy is not null || !policyName.Contains('.', StringComparison.Ordinal))
        {
            return policy;
        }

        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(AppClaimTypes.Permission, policyName)
            .Build();
    }
}

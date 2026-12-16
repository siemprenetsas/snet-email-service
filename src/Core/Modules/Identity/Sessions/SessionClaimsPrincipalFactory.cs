using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Core.Modules.Identity.Sessions;

// Agrega a los claims de Identity los de la sesión (tenant, permisos, suplantación) según SessionSelection.
internal sealed class SessionClaimsPrincipalFactory(
    UserManager<User> userManager,
    IOptions<IdentityOptions> options,
    SessionSelection selection,
    SessionClaims sessionClaims)
    : UserClaimsPrincipalFactory<User>(userManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(User user)
    {
        ClaimsIdentity identity = await base.GenerateClaimsAsync(user);
        identity.AddClaims(await sessionClaims.BuildAsync(user, selection.TenantId, selection.Impersonation, CancellationToken.None));
        return identity;
    }
}

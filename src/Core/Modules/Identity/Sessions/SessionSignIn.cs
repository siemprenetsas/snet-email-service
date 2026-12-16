using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;

namespace Core.Modules.Identity.Sessions;

// Emite la cookie de sesión con el tenant (o la suplantación) elegidos. Devuelve el principal emitido para
// construir la respuesta en la misma petición (HttpContext.User aún no cambia).
internal sealed class SessionSignIn(
    SignInManager<User> signInManager,
    SessionSelection selection,
    IHttpContextAccessor httpContextAccessor)
{
    public async Task<ClaimsPrincipal> SignInAsync(User user, Guid? tenantId, ImpersonationGrant? impersonation = null)
    {
        selection.TenantId = tenantId;
        selection.Impersonation = impersonation;

        ClaimsPrincipal principal = await signInManager.CreateUserPrincipalAsync(user);
        await HttpContext.SignInAsync(
            IdentityConstants.ApplicationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = false });
        return principal;
    }

    public Task SignOutAsync() => HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);

    private HttpContext HttpContext =>
        httpContextAccessor.HttpContext ?? throw new InvalidOperationException("No hay una petición HTTP en curso.");
}

using System.Globalization;
using System.Security.Claims;
using Core.Shared.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Core.Modules.Identity.Sessions;

// Eventos de la cookie de sesión:
//  - En cada petición: si la suplantación venció, la sesión vuelve de inmediato a la del SuperAdmin.
//  - Cada minuto (SecurityStampValidator): si el security stamp cambió (contraseña restablecida) se cierra la
//    sesión; si no, se recalculan tenant y permisos (cambio de rol, membresía quitada, tenant suspendido).
internal static class SessionValidation
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        if (context.Principal is { } principal && ImpersonationExpired(principal, context.HttpContext.RequestServices))
        {
            var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<User>>();
            User? user = await signIn.UserManager.GetUserAsync(principal);
            if (user is null)
            {
                context.RejectPrincipal();
                return;
            }

            context.ReplacePrincipal(await signIn.CreateUserPrincipalAsync(user));
            context.ShouldRenew = true;
            return;
        }

        await SecurityStampValidator.ValidatePrincipalAsync(context);
    }

    // Tras verificar el stamp, Identity crea el principal sin selección; aquí se recalculan los claims de sesión
    // conservando el tenant y la suplantación de la cookie actual.
    public static async Task RefreshingPrincipalAsync(SecurityStampRefreshingPrincipalContext context, HttpContext? httpContext)
    {
        if (httpContext is null || context.CurrentPrincipal is null || context.NewPrincipal?.Identity is not ClaimsIdentity identity)
        {
            return;
        }

        IServiceProvider services = httpContext.RequestServices;
        User? user = await services.GetRequiredService<UserManager<User>>().GetUserAsync(context.NewPrincipal);
        if (user is null)
        {
            return;
        }

        (Guid? tenantId, ImpersonationGrant? impersonation) = SessionClaims.ReadSelection(context.CurrentPrincipal);
        List<Claim> claims = await services.GetRequiredService<SessionClaims>()
            .BuildAsync(user, tenantId, impersonation, httpContext.RequestAborted);

        foreach (Claim claim in identity.Claims.Where(c => SessionClaims.ManagedClaimTypes.Contains(c.Type)).ToList())
        {
            identity.RemoveClaim(claim);
        }

        identity.AddClaims(claims);
    }

    private static bool ImpersonationExpired(ClaimsPrincipal principal, IServiceProvider services) =>
        long.TryParse(principal.FindFirstValue(AppClaimTypes.ImpersonationExpiresAt), CultureInfo.InvariantCulture, out long expires)
        && DateTimeOffset.FromUnixTimeSeconds(expires) <= services.GetRequiredService<TimeProvider>().GetUtcNow();
}

// El contexto de refresco de Identity no expone la petición: se toma del IHttpContextAccessor.
internal sealed class ConfigureSessionRefresh(IHttpContextAccessor httpContextAccessor)
    : IConfigureOptions<SecurityStampValidatorOptions>
{
    public void Configure(SecurityStampValidatorOptions options)
    {
        options.ValidationInterval = SessionValidation.Interval;
        options.OnRefreshingPrincipal = context =>
            SessionValidation.RefreshingPrincipalAsync(context, httpContextAccessor.HttpContext);
    }
}

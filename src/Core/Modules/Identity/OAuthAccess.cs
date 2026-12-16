using System.Security.Claims;
using System.Text.Encodings.Web;

using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Modules.Tenants.Contracts;
using Core.Shared;
using Core.Shared.Security;

using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;

namespace Core.Modules.Identity;

internal sealed class OAuthAccess(IServiceScopeFactory scopes, TimeProvider clock)
{
    public async Task<OAuthConnection?> CheckAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.GetClaim(AppClaimTypes.TenantId), out Guid tenant) ||
            !Guid.TryParse(principal.GetClaim(OpenIddictConstants.Claims.Subject), out Guid user) ||
            !Guid.TryParse(principal.GetClaim(AppClaimTypes.CredentialId), out Guid id))
        {
            return null;
        }

        // El token ya está validado criptográficamente. El contexto aún no tiene un usuario HTTP autenticado.
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantContextSetter>().Set(tenant, user);
        var db = services.GetRequiredService<AppDbContext>();
        var authorization = principal.GetAuthorizationId();
        var connection = await db.Set<OAuthConnection>().AsNoTracking().SingleOrDefaultAsync(c =>
            c.Id == id && c.UserId == user && c.AuthorizationId == authorization && c.RevokedAt == null, ct);
        if (connection is null || connection.ExpiresAt <= clock.GetUtcNow() ||
            connection.ClientId != principal.GetClaim(AppClaimTypes.OAuthClient) ||
            (await services.GetRequiredService<ITenantsApi>().GetAsync(tenant, ct))?.IsActive != true)
        {
            return null;
        }

        var member = await db.Set<Membership>().AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == connection.MembershipId && m.UserId == user, ct);
        return member is not null && connection.Permissions.All(p => RolePermissions.For(member.Role).Contains(p)) ? connection : null;
    }
}

internal sealed class OAuthAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, OAuthAccess access) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Agent";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var result = await Context.AuthenticateAsync(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        if (result.Principal is not { } principal || await access.CheckAsync(principal, Context.RequestAborted) is not { } grant)
        {
            return AuthenticateResult.Fail("Autorización inválida o revocada.");
        }

        var identity = new ClaimsIdentity(SchemeName);
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, grant.UserId.ToString()));
        identity.AddClaim(new Claim(AppClaimTypes.TenantId, grant.TenantId.ToString()));
        identity.AddClaim(new Claim(AppClaimTypes.CredentialId, grant.Id.ToString()));
        identity.AddClaim(new Claim(AppClaimTypes.OAuthClient, grant.ClientId));
        foreach (string permission in grant.Permissions)
        {
            if (IntegrationPermissions.ScopeOf(permission) is { } scope && grant.Scopes.Contains(scope) && principal.HasScope(scope))
            {
                identity.AddClaim(new Claim(AppClaimTypes.Permission, permission));
            }
        }

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
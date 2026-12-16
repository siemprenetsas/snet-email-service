using System.Security.Claims;

using Core.Infrastructure.Auth;
using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Shared;
using Core.Shared.Security;

using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;

using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Core.Modules.Identity;

internal static class OAuthEndpoints
{
    private const string Server = OpenIddictServerAspNetCoreDefaults.AuthenticationScheme;
    private static readonly string[] Schemes = [Server];

    internal static void Map(IEndpointRouteBuilder app)
    {
        // El middleware de OpenIddict valida las peticiones de protocolo antes del passthrough.
        app.MapGet("/connect/authorize", AuthorizeAsync).AllowAnonymous().ExcludeFromDescription();
        app.MapPost("/connect/token", ExchangeAsync).AllowAnonymous().ExcludeFromDescription();
    }

    private static async Task<IResult> AuthorizeAsync(HttpContext http, ConsentStore store, ITenantContext tenant,
        IOpenIddictApplicationManager clients, IOpenIddictAuthorizationManager grants, AppDbContext db,
        TimeProvider clock, IAuditLog audit, OAuthOrigin origin, CancellationToken ct)
    {
        var request = http.GetOpenIddictServerRequest()!;
        var client = (ClientMetadata)http.Items[typeof(ClientMetadata)]!;
        if (http.Items[typeof(ConsentDecision)] is not ConsentDecision decision)
        {
            string browser = SecureTokens.Generate();
            http.Response.Cookies.Append("__Host-consent", browser, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
                MaxAge = TimeSpan.FromMinutes(5),
            });
            string ticket = await store.SaveAsync(new PendingConsent(http.Request.QueryString.Value!, client.Id,
                client.Name, request.GetScopes().ToArray(), browser));
            return Results.Redirect("/oauth/consent?request=" + ticket);
        }

        if (!decision.Approved || tenant.UserId != decision.User || tenant.TenantId != decision.Tenant ||
            client.Id != decision.Consent.ClientId || client.Name != decision.Consent.Name ||
            tenant.ImpersonatorId is not null || !tenant.HasPermission(IdentityPermissions.ConnectionsManage))
        {
            return Results.Forbid(authenticationSchemes: Schemes);
        }

        var membership = await db.Set<Membership>().SingleOrDefaultAsync(m => m.UserId == decision.User, ct);
        string[] permissions = membership is null ? [] : IntegrationPermissions.Grant(request.GetScopes(), RolePermissions.For(membership.Role));
        if (membership is null || permissions.Length == 0)
        {
            return Results.Forbid(authenticationSchemes: Schemes);
        }

        string subject = decision.User.ToString();
        var identity = new ClaimsIdentity(Server);
        identity.SetClaim(Claims.Subject, subject);
        identity.SetClaim(AppClaimTypes.TenantId, decision.Tenant.ToString());
        identity.SetClaim(AppClaimTypes.OAuthClient, client.Id);
        identity.SetScopes(request.GetScopes());
        identity.SetResources(origin.Resource);

        var app = (await clients.FindByClientIdAsync(client.Id, ct))!;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var grant = await grants.CreateAsync(identity, subject, (await clients.GetIdAsync(app, ct))!,
            AuthorizationTypes.Permanent, identity.GetScopes(), ct);
        var connection = new OAuthConnection
        {
            UserId = decision.User,
            MembershipId = membership.Id,
            ClientId = client.Id,
            ClientName = client.Name,
            AuthorizationId = (await grants.GetIdAsync(grant, ct))!,
            Scopes = decision.Consent.Scopes,
            Permissions = permissions,
            ExpiresAt = clock.GetUtcNow().Add(request.HasScope(Scopes.OfflineAccess) ? TimeSpan.FromDays(30) : TimeSpan.FromMinutes(15)),
        };
        db.Add(connection);
        audit.RecordSecurity("security.oauth.authorized", new { connection.Id, connection.ClientId, connection.Scopes });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        identity.SetAuthorizationId(connection.AuthorizationId);
        identity.SetClaim(AppClaimTypes.CredentialId, connection.Id.ToString());
        identity.SetDestinations(claim => claim.Type is Claims.Subject or AppClaimTypes.TenantId or AppClaimTypes.CredentialId or
            AppClaimTypes.OAuthClient ? [Destinations.AccessToken] : []);
        return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: Server);
    }

    private static async Task<IResult> ExchangeAsync(HttpContext http, OAuthAccess access, OAuthOrigin origin, CancellationToken ct)
    {
        var request = http.GetOpenIddictServerRequest()!;
        var principal = (await http.AuthenticateAsync(Server)).Principal;
        if (principal is null || !request.GetResources().SequenceEqual([origin.Resource]) ||
            await access.CheckAsync(principal, ct) is not { } grant || grant.ClientId != request.ClientId ||
            request.GetScopes().Except(grant.Scopes, StringComparer.Ordinal).Any())
        {
            return Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
            { [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant }), Schemes);
        }

        if (request.GetScopes().Length > 0)
        {
            principal.SetScopes(request.GetScopes());
        }

        return Results.SignIn(principal, authenticationScheme: Server);
    }
}
using System.Security.Claims;
using System.Text.Encodings.Web;

using Core.Modules.Tenants.Contracts;
using Core.Shared.Security;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Core.Modules.Identity;

internal sealed class ApiKeyAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, PlatformQueries queries, ITenantsApi tenants, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    internal const string SchemeName = "ApiKey";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string header = Request.Headers.Authorization.ToString();
        if (header.Length == 53 && header.StartsWith("Bearer sk_", StringComparison.OrdinalIgnoreCase))
        {
            string secret = header[7..];
            var key = await queries.KeyByPrefixAsync(secret[..15], Context.RequestAborted);
            if (key is not null && key.Accepts(secret, clock.GetUtcNow()) &&
                (await tenants.GetAsync(key.TenantId, Context.RequestAborted))?.IsActive == true)
            {
                var identity = new ClaimsIdentity(SchemeName);
                identity.AddClaim(new Claim(AppClaimTypes.TenantId, key.TenantId.ToString()));
                identity.AddClaim(new Claim(AppClaimTypes.CredentialId, key.Id.ToString()));
                identity.AddClaims(key.Permissions.Select(p => new Claim(AppClaimTypes.Permission, p)));
                return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
            }
        }

        return AuthenticateResult.Fail("Clave de integración inválida.");
    }
}
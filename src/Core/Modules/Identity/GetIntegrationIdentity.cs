using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Shared;
using Core.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;
using Core.Modules.Tenants.Contracts;
using Core.Shared.Security;

namespace Core.Modules.Identity;

public static class GetIntegrationIdentity
{
    public sealed record Response(Guid TenantId, string TenantName, string CredentialType, string CredentialId, string[] Permissions);

    [WolverineIgnore]
    internal sealed class Handler(ITenantContext tenant, ITenantsApi tenants, IHttpContextAccessor accessor)
    {
        public async Task<Result<Response>> Handle(CancellationToken ct)
        {
            var actor = accessor.HttpContext!.User;
            if (tenant.TenantId is not Guid id || actor.FindFirst(AppClaimTypes.CredentialId)?.Value is not string credential ||
                await tenants.GetAsync(id, ct) is not { IsActive: true } info)
            {
                return Error.Unauthorized("identity.integration.invalid", "La credencial no es válida.");
            }

            return new Response(id, info.Name, actor.HasClaim(c => c.Type == AppClaimTypes.OAuthClient) ? "oauth" : "api_key",
                credential, actor.FindAll(AppClaimTypes.Permission).Select(c => c.Value).Order(StringComparer.Ordinal).ToArray());
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet("/integration", async (Handler handler, CancellationToken ct) =>
                (await handler.Handle(ct)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(GetIntegrationIdentity)).WithSummary("Consulta la identidad y los permisos de la integración")
            .WithMetadata(new PublicIntegration()).RequirePermission(IdentityPermissions.IntegrationRead);
}
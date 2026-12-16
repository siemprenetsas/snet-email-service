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

using OpenIddict.Abstractions;

namespace Core.Modules.Identity;

public static class RevokeAuthorizedConnection
{
    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db, IOpenIddictAuthorizationManager grants, IOpenIddictTokenManager tokens,
        ITenantContext tenant, IAuditLog audit, TimeProvider clock)
    {
        public async Task<Result> Handle(Guid id, CancellationToken ct)
        {
            var connection = await db.Set<OAuthConnection>()
                .SingleOrDefaultAsync(c => c.Id == id && c.UserId == tenant.UserId && c.RevokedAt == null, ct);
            if (connection is null)
            {
                return Error.NotFound("identity.connection.not_found", "La conexión no existe.");
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var authorization = await grants.FindByIdAsync(connection.AuthorizationId, ct);
            if (authorization is not null)
            {
                await grants.TryRevokeAsync(authorization, ct);
            }

            await tokens.RevokeByAuthorizationIdAsync(connection.AuthorizationId, ct);
            connection.Revoke(clock.GetUtcNow());
            audit.RecordSecurity("security.oauth.revoked", new { id });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapDelete("/connections/{id:guid}", async (Guid id, Handler handler, CancellationToken ct) =>
                (await handler.Handle(id, ct)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(RevokeAuthorizedConnection)).WithSummary("Revoca una conexión y sus tokens")
            .RequirePermission(IdentityPermissions.ConnectionsManage);
}
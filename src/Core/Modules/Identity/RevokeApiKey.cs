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

namespace Core.Modules.Identity;

public static class RevokeApiKey
{
    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit, ITenantContext tenant, TimeProvider clock)
    {
        public async Task<Result> Handle(Guid id, CancellationToken ct)
        {
            var key = await outbox.DbContext.Set<ApiKey>().SingleOrDefaultAsync(k => k.Id == id, ct);
            if (key is null)
            {
                return Error.NotFound("identity.apikey.not_found", "No se encontró la clave.");
            }

            var result = key.Revoke(tenant.UserId!.Value, clock.GetUtcNow());
            if (result.IsFailure)
            {
                return result;
            }

            audit.RecordSecurity("security.apikey.revoked", new { id, key.Prefix });
            await outbox.SaveChangesAndFlushMessagesAsync(ct);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapDelete("/api-keys/{id:guid}", async (Guid id, Handler handler, CancellationToken ct) =>
                (await handler.Handle(id, ct)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(RevokeApiKey)).WithSummary("Revoca una clave del tenant")
            .RequirePermission(IdentityPermissions.ApiKeysManage);
}
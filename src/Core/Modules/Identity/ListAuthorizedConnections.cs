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

public static class ListAuthorizedConnections
{
    public sealed record Response(Guid Id, string ClientId, string ClientName, string[] Scopes, string[] Permissions,
        DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db, ITenantContext tenant, TimeProvider clock)
    {
        public async Task<Result<Response[]>> Handle(CancellationToken ct)
        {
            var now = clock.GetUtcNow();
            return await db.Set<OAuthConnection>().AsNoTracking()
                .Where(c => c.UserId == tenant.UserId && c.RevokedAt == null && c.ExpiresAt > now)
                .OrderByDescending(c => c.Id)
                .Select(c => new Response(c.Id, c.ClientId, c.ClientName, c.Scopes, c.Permissions, c.CreatedAt, c.ExpiresAt))
                .ToArrayAsync(ct);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet("/connections", async (Handler handler, CancellationToken ct) =>
                (await handler.Handle(ct)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(ListAuthorizedConnections)).WithSummary("Lista mis conexiones autorizadas")
            .RequirePermission(IdentityPermissions.ConnectionsManage);
}
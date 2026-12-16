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

public static class ListApiKeys
{
    public sealed record Response(Guid Id, string Name, string Prefix, string[] Permissions,
        DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt, DateTimeOffset? RevokedAt);

    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db)
    {
        public async Task<Result<Response[]>> Handle(CancellationToken ct) =>
            await db.Set<ApiKey>().AsNoTracking().OrderByDescending(k => k.Id)
                .Select(k => new Response(k.Id, k.Name, k.Prefix, k.Permissions, k.CreatedAt, k.ExpiresAt, k.RevokedAt))
                .ToArrayAsync(ct);
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet("/api-keys", async (Handler handler, CancellationToken ct) =>
                (await handler.Handle(ct)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(ListApiKeys)).WithSummary("Lista las claves del tenant")
            .RequirePermission(IdentityPermissions.ApiKeysManage);
}
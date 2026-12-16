using Core.Infrastructure.Persistence;
using Core.Modules.Tenants.Contracts;
using Core.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;

namespace Core.Modules.Tenants;

// SuperAdmin: planes disponibles al crear un tenant.
public static class ListPlans
{
    public sealed record Item(Guid Id, string Name, int MonthlyEmailQuota, int MaxSendRatePerMinute);

    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db)
    {
        public Task<List<Item>> Handle(CancellationToken cancellationToken) =>
            db.Set<Plan>()
                .AsNoTracking()
                .OrderBy(p => p.MonthlyEmailQuota)
                .Select(p => new Item(p.Id, p.Name, p.MonthlyEmailQuota, p.MaxSendRatePerMinute))
                .ToListAsync(cancellationToken);
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/plans",
                async Task<Ok<List<Item>>> (Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.Handle(cancellationToken)))
            .WithName(nameof(ListPlans))
            .WithSummary("Lista los planes disponibles")
            .RequirePermission(TenantsPermissions.Read);
}

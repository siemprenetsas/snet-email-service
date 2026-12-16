using Core.Infrastructure.Persistence;
using Core.Modules.Tenants.Contracts;
using Core.Shared.Http;
using Core.Shared.Pagination;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;

namespace Core.Modules.Tenants;

// SuperAdmin: tenants de la plataforma, los más recientes primero.
public static class ListTenants
{
    public sealed record Request(
        [FromQuery(Name = "cursor")] Guid? Cursor,
        [FromQuery(Name = "pageSize")] int? PageSize);

    public sealed record Item(Guid Id, string Name, string Status, string PlanName, DateTimeOffset CreatedAt);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.PageSize)
                .InclusiveBetween(1, CursorPageRequest.MaxPageSize)
                .When(x => x.PageSize is not null)
                .WithMessage($"El tamaño de página debe estar entre 1 y {CursorPageRequest.MaxPageSize}.");
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db)
    {
        public Task<CursorPage<Item>> Handle(Request request, CancellationToken cancellationToken)
        {
            var page = new CursorPageRequest(request.Cursor, request.PageSize);

            return db.Set<Tenant>()
                .AsNoTracking()
                .Where(t => page.Cursor == null || t.Id < page.Cursor)
                .OrderByDescending(t => t.Id)
                .Join(db.Set<Plan>(), t => t.PlanId, p => p.Id, (t, p) =>
                    new Item(t.Id, t.Name, t.Status.ToString(), p.Name, t.CreatedAt))
                .ToCursorPageAsync(page, item => item.Id, cancellationToken);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/",
                async Task<Ok<CursorPage<Item>>> ([AsParameters] Request request, Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.Handle(request, cancellationToken)))
            .WithName(nameof(ListTenants))
            .WithSummary("Lista los tenants de la plataforma")
            .WithValidation<Request>()
            .RequirePermission(TenantsPermissions.Read);
}

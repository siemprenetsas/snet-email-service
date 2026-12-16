using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Modules.Templates.Contracts;
using Core.Shared;
using Core.Shared.Http;
using Core.Shared.Pagination;

using FluentValidation;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Wolverine.Attributes;

namespace Core.Modules.Templates;

// Historial de versiones de una plantilla, la más reciente primero (sin el contenido).
public static class ListTemplateVersions
{
    public sealed record Request(
        [FromQuery(Name = "cursor")] Guid? Cursor,
        [FromQuery(Name = "pageSize")] int? PageSize);

    public sealed record Item(
        Guid Id,
        int Number,
        string Status,
        string Subject,
        bool IsCurrent,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? PublishedAt,
        string? PublishedByName);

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
    internal sealed class Handler(AppDbContext db, IIdentityApi identity)
    {
        public async Task<Result<CursorPage<Item>>> Handle(Guid id, Request request, CancellationToken cancellationToken)
        {
            var template = await db.Set<Template>().AsNoTracking()
                .Where(t => t.Id == id)
                .Select(t => new { t.PublishedVersionId })
                .SingleOrDefaultAsync(cancellationToken);
            if (template is null)
            {
                return TemplateErrors.NotFound;
            }

            var pageRequest = new CursorPageRequest(request.Cursor, request.PageSize);
            Guid? current = template.PublishedVersionId;
            CursorPage<Row> page = await db.Set<TemplateVersion>().AsNoTracking()
                .Where(v => v.TemplateId == id)
                .Where(v => pageRequest.Cursor == null || v.Id < pageRequest.Cursor)
                .OrderByDescending(v => v.Id)
                .Select(v => new Row(v.Id, v.Number, v.Status, v.Subject, v.UpdatedAt ?? v.CreatedAt, v.PublishedAt, v.PublishedBy))
                .ToCursorPageAsync(pageRequest, row => row.Id, cancellationToken);

            Guid[] userIds = page.Items.Where(r => r.PublishedBy is not null).Select(r => r.PublishedBy!.Value).Distinct().ToArray();
            IReadOnlyDictionary<Guid, string> names = await identity.GetDisplayNamesAsync(userIds, cancellationToken);
            Item[] items = page.Items
                .Select(r => new Item(
                    r.Id, r.Number, r.Status.ToString(), r.Subject, r.Id == current, r.UpdatedAt, r.PublishedAt,
                    r.PublishedBy is { } user && names.TryGetValue(user, out string? name) ? name : null))
                .ToArray();
            return new CursorPage<Item>(items, page.NextCursor);
        }

        private sealed record Row(
            Guid Id, int Number, TemplateVersionStatus Status, string Subject, DateTimeOffset UpdatedAt,
            DateTimeOffset? PublishedAt, Guid? PublishedBy);
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/{id:guid}/versions",
                async (Guid id, [AsParameters] Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(ListTemplateVersions))
            .WithSummary("Lista las versiones de una plantilla")
            .WithValidation<Request>()
            .RequirePermission(TemplatesPermissions.Read);
}

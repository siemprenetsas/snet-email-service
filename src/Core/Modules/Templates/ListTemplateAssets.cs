using Core.Infrastructure.Persistence;
using Core.Modules.Templates.Contracts;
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

namespace Core.Modules.Templates;

// Biblioteca de imágenes del tenant (sin las archivadas), las más recientes primero.
public static class ListTemplateAssets
{
    public sealed record Request(
        [FromQuery(Name = "cursor")] Guid? Cursor,
        [FromQuery(Name = "pageSize")] int? PageSize);

    public sealed record Item(Guid Id, string Url, string FileName, string ContentType, long Size, DateTimeOffset CreatedAt);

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
            return db.Set<TemplateAsset>().AsNoTracking()
                .Where(a => a.ArchivedAt == null)
                .Where(a => page.Cursor == null || a.Id < page.Cursor)
                .OrderByDescending(a => a.Id)
                .Select(a => new Item(a.Id, a.Url, a.FileName, a.ContentType, a.Size, a.CreatedAt))
                .ToCursorPageAsync(page, item => item.Id, cancellationToken);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/assets",
                async Task<Ok<CursorPage<Item>>> ([AsParameters] Request request, Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.Handle(request, cancellationToken)))
            .WithName(nameof(ListTemplateAssets))
            .WithSummary("Lista las imágenes de las plantillas")
            .WithValidation<Request>()
            .RequirePermission(TemplatesPermissions.Read);
}

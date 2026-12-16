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

// Plantillas del tenant, las más recientes primero. Por defecto solo las activas.
public static class ListTemplates
{
    public const int SearchMaxLength = 200;

    public sealed record Request(
        [FromQuery(Name = "q")] string? Q,
        [FromQuery(Name = "status")] string? Status,
        [FromQuery(Name = "cursor")] Guid? Cursor,
        [FromQuery(Name = "pageSize")] int? PageSize);

    public sealed record Item(
        Guid Id,
        string Name,
        string? Description,
        string Status,
        int? PublishedNumber,
        bool HasDraft,
        DateTimeOffset UpdatedAt);

    // Valores de `status`: active (por defecto), archived o all.
    public static class StatusFilter
    {
        public const string Active = "active";
        public const string Archived = "archived";
        public const string All = "all";
    }

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Q)
                .MaximumLength(SearchMaxLength).WithMessage($"La búsqueda admite máximo {SearchMaxLength} caracteres.");
            RuleFor(x => x.Status)
                .Must(s => s is null or StatusFilter.Active or StatusFilter.Archived or StatusFilter.All)
                .WithMessage("El estado debe ser active, archived o all.");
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
            IQueryable<Template> query = db.Set<Template>().AsNoTracking();

            query = (request.Status ?? StatusFilter.Active) switch
            {
                StatusFilter.Archived => query.Where(t => t.Status == TemplateStatus.Archived),
                StatusFilter.All => query,
                _ => query.Where(t => t.Status == TemplateStatus.Active),
            };

            if (!string.IsNullOrWhiteSpace(request.Q))
            {
                string pattern = $"%{EscapeLike(request.Q.Trim())}%";
                query = query.Where(t => EF.Functions.ILike(t.Name, pattern, "\\"));
            }

            return query
                .Where(t => page.Cursor == null || t.Id < page.Cursor)
                .OrderByDescending(t => t.Id)
                .Select(t => new Item(
                    t.Id, t.Name, t.Description, t.Status.ToString(), t.PublishedNumber, t.DraftVersionId != null,
                    t.UpdatedAt ?? t.CreatedAt))
                .ToCursorPageAsync(page, item => item.Id, cancellationToken);
        }

        // La búsqueda es literal: %, _ y \ no actúan como comodines.
        private static string EscapeLike(string value) =>
            value.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal);
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/",
                async Task<Ok<CursorPage<Item>>> ([AsParameters] Request request, Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.Handle(request, cancellationToken)))
            .WithName(nameof(ListTemplates))
            .WithSummary("Lista las plantillas del tenant")
            .WithValidation<Request>()
            .WithMetadata(new PublicIntegration())
            .RequirePermission(TemplatesPermissions.Read);
}

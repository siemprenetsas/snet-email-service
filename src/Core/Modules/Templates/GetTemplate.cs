using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Modules.Templates.Contracts;
using Core.Shared;
using Core.Shared.Http;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Wolverine.Attributes;

namespace Core.Modules.Templates;

// Metadatos de una plantilla con su borrador y su versión publicada. `Revision` es el token que deben enviar las
// operaciones que la modifican.
public static class GetTemplate
{
    public sealed record Response(
        Guid Id,
        string Name,
        string? Description,
        string Status,
        int Revision,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? ArchivedAt,
        GetTemplateVersion.Response? Draft,
        GetTemplateVersion.Response? Published);

    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db, IIdentityApi identity)
    {
        public async Task<Result<Response>> Handle(Guid id, CancellationToken cancellationToken)
        {
            var template = await db.Set<Template>().AsNoTracking()
                .Where(t => t.Id == id)
                .Select(t => new
                {
                    t.Id, t.Name, t.Description, t.Status, t.Revision, t.CreatedAt, t.UpdatedAt, t.ArchivedAt,
                    t.DraftVersionId, t.PublishedVersionId,
                })
                .SingleOrDefaultAsync(cancellationToken);
            if (template is null)
            {
                return TemplateErrors.NotFound;
            }

            Guid?[] ids = [template.DraftVersionId, template.PublishedVersionId];
            List<GetTemplateVersion.Response> rows = await GetTemplateVersion
                .Project(db.Set<TemplateVersion>().Where(v => v.TemplateId == id && ids.Contains(v.Id)))
                .ToListAsync(cancellationToken);
            IReadOnlyList<GetTemplateVersion.Response> versions =
                await GetTemplateVersion.WithNamesAsync(identity, rows, cancellationToken);

            return new Response(
                template.Id, template.Name, template.Description, template.Status.ToString(), template.Revision,
                template.CreatedAt, template.UpdatedAt ?? template.CreatedAt, template.ArchivedAt,
                versions.SingleOrDefault(v => v.Id == template.DraftVersionId),
                versions.SingleOrDefault(v => v.Id == template.PublishedVersionId));
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/{id:guid}",
                async (Guid id, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(GetTemplate))
            .WithSummary("Obtiene una plantilla con su borrador y su versión publicada")
            .WithMetadata(new PublicIntegration())
            .RequirePermission(TemplatesPermissions.Read);
}

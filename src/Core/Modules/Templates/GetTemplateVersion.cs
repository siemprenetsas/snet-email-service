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

// Una versión de una plantilla con su contenido. El contenido lo escribieron personas del tenant: quien lo muestre lo
// trata como dato (la SPA lo renderiza en un iframe con sandbox; MCP lo devuelve como texto).
public static class GetTemplateVersion
{
    public sealed record Response(
        Guid Id,
        Guid TemplateId,
        int Number,
        string Status,
        string Subject,
        string Html,
        string? Text,
        string? SampleData,
        string[] Variables,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? PublishedAt,
        Guid? PublishedBy,
        string? PublishedByName);

    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db, IIdentityApi identity)
    {
        public async Task<Result<Response>> Handle(Guid templateId, Guid versionId, CancellationToken cancellationToken)
        {
            Response? version = await Project(db.Set<TemplateVersion>().Where(v => v.Id == versionId && v.TemplateId == templateId))
                .SingleOrDefaultAsync(cancellationToken);
            if (version is null)
            {
                return TemplateErrors.VersionNotFound;
            }

            return (await WithNamesAsync(identity, [version], cancellationToken))[0];
        }
    }

    internal static IQueryable<Response> Project(IQueryable<TemplateVersion> versions) =>
        versions.AsNoTracking().Select(v => new Response(
            v.Id, v.TemplateId, v.Number, v.Status.ToString(), v.Subject, v.Html, v.Text, v.SampleData, v.Variables,
            v.UpdatedAt ?? v.CreatedAt, v.PublishedAt, v.PublishedBy, null));

    // Nombre de quien publicó cada versión (Identity lo resuelve por su contrato).
    internal static async Task<IReadOnlyList<Response>> WithNamesAsync(
        IIdentityApi identity, IReadOnlyList<Response> versions, CancellationToken cancellationToken)
    {
        Guid[] userIds = versions.Where(v => v.PublishedBy is not null).Select(v => v.PublishedBy!.Value).Distinct().ToArray();
        IReadOnlyDictionary<Guid, string> names = await identity.GetDisplayNamesAsync(userIds, cancellationToken);
        return versions
            .Select(v => v.PublishedBy is { } user && names.TryGetValue(user, out string? name) ? v with { PublishedByName = name } : v)
            .ToList();
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/{id:guid}/versions/{versionId:guid}",
                async (Guid id, Guid versionId, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, versionId, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(GetTemplateVersion))
            .WithSummary("Obtiene una versión de una plantilla")
            .RequirePermission(TemplatesPermissions.Read);
}

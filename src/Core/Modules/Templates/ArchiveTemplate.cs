using Core.Infrastructure.Persistence;
using Core.Modules.Templates.Contracts;
using Core.Shared;
using Core.Shared.Http;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Templates;

// Archiva una plantilla: deja de listarse por defecto, no se edita y no sirve para envíos nuevos. Sus versiones se
// conservan (los envíos ya hechos las referencian) y se puede reactivar.
public static class ArchiveTemplate
{
    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit, TimeProvider clock)
    {
        public async Task<Result> Handle(Guid id, CancellationToken cancellationToken)
        {
            Template? template = await outbox.DbContext.Set<Template>().SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (template is null)
            {
                return TemplateErrors.NotFound;
            }

            Result archived = template.Archive(clock.GetUtcNow());
            if (archived.IsFailure)
            {
                return archived;
            }

            audit.RecordBusiness("templates.template.archived", nameof(Template), template.Id);
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/{id:guid}/archive",
                async (Guid id, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, cancellationToken)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(ArchiveTemplate))
            .WithSummary("Archiva una plantilla")
            .RequirePermission(TemplatesPermissions.Write);
}

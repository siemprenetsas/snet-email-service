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

// Reactiva una plantilla archivada con su borrador y su versión publicada tal como estaban.
public static class UnarchiveTemplate
{
    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
    {
        public async Task<Result> Handle(Guid id, CancellationToken cancellationToken)
        {
            Template? template = await outbox.DbContext.Set<Template>().SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (template is null)
            {
                return TemplateErrors.NotFound;
            }

            Result restored = template.Unarchive();
            if (restored.IsFailure)
            {
                return restored;
            }

            audit.RecordBusiness("templates.template.unarchived", nameof(Template), template.Id);
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/{id:guid}/unarchive",
                async (Guid id, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, cancellationToken)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(UnarchiveTemplate))
            .WithSummary("Reactiva una plantilla archivada")
            .RequirePermission(TemplatesPermissions.Write);
}

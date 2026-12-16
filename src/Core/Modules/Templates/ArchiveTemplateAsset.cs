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

// Quita una imagen de la biblioteca. El archivo sigue publicado: los correos enviados la referencian por URL.
public static class ArchiveTemplateAsset
{
    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit, TimeProvider clock)
    {
        public async Task<Result> Handle(Guid id, CancellationToken cancellationToken)
        {
            TemplateAsset? asset = await outbox.DbContext.Set<TemplateAsset>().SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
            if (asset is null)
            {
                return TemplateErrors.AssetNotFound;
            }

            Result archived = asset.Archive(clock.GetUtcNow());
            if (archived.IsFailure)
            {
                return archived;
            }

            audit.RecordBusiness("templates.asset.archived", nameof(TemplateAsset), asset.Id, new { asset.StorageKey });
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapDelete(
                "/assets/{id:guid}",
                async (Guid id, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, cancellationToken)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(ArchiveTemplateAsset))
            .WithSummary("Quita una imagen de la biblioteca")
            .RequirePermission(TemplatesPermissions.Write);
}

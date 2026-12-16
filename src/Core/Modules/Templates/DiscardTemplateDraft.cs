using Core.Infrastructure.Persistence;
using Core.Modules.Templates.Contracts;
using Core.Shared;
using Core.Shared.Http;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Templates;

// Descarta el borrador y deja la plantilla en su versión publicada. Una plantilla nunca publicada se archiva en vez
// de descartar su único borrador.
public static class DiscardTemplateDraft
{
    public sealed record Response(Guid Id, int Revision);

    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
    {
        public async Task<Result<Response>> Handle(Guid id, int revision, CancellationToken cancellationToken)
        {
            AppDbContext db = outbox.DbContext;
            Template? template = await db.Set<Template>().SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (template is null)
            {
                return TemplateErrors.NotFound;
            }

            Result current = template.EnsureRevision(revision);
            if (current.IsFailure)
            {
                return current.Error;
            }

            TemplateVersion? draft = await db.LoadDraftAsync(template, cancellationToken);
            if (draft is null)
            {
                return template.IsArchived ? TemplateErrors.Archived : TemplateErrors.NoDraft;
            }

            Result discarded = template.DiscardDraft(draft);
            if (discarded.IsFailure)
            {
                return discarded.Error;
            }

            db.Set<TemplateVersion>().Remove(draft);
            audit.RecordBusiness("templates.draft.discarded", nameof(Template), template.Id,
                new { VersionId = draft.Id, draft.Number });
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            return new Response(template.Id, template.Revision);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapDelete(
                "/{id:guid}/draft",
                async (Guid id, [FromQuery(Name = "revision")] int revision, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, revision, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(DiscardTemplateDraft))
            .WithSummary("Descarta el borrador de una plantilla publicada")
            .RequirePermission(TemplatesPermissions.Write);
}

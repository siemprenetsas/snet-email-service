using Core.Infrastructure.Persistence;
using Core.Modules.Templates.Contracts;
using Core.Shared;
using Core.Shared.Http;

using FluentValidation;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Templates;

// Publica el borrador: queda inmutable y pasa a ser la versión que usan los envíos nuevos. Además de la sintaxis,
// bloquean las variables desconocidas, las etiquetas no admitidas y el contenido prohibido.
public static class PublishTemplate
{
    public sealed record Request(int Revision);

    public sealed record Response(Guid Id, int Revision, Guid VersionId, int Number);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.Revision).GreaterThan(0).WithMessage("La revisión es obligatoria.");
    }

    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit, ITenantContext tenant, TimeProvider clock)
    {
        public async Task<Result<Response>> Handle(Guid id, Request request, CancellationToken cancellationToken)
        {
            AppDbContext db = outbox.DbContext;
            Template? template = await db.Set<Template>().SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (template is null)
            {
                return TemplateErrors.NotFound;
            }

            Result current = template.EnsureRevision(request.Revision);
            if (current.IsFailure)
            {
                return current.Error;
            }

            TemplateVersion? draft = await db.LoadDraftAsync(template, cancellationToken);
            if (draft is null)
            {
                return template.IsArchived ? TemplateErrors.Archived : TemplateErrors.NoDraft;
            }

            IReadOnlyList<TemplateDiagnostic> blockers = TemplateEngine.Analyze(draft.Content).PublishBlockers;
            if (blockers.Count > 0)
            {
                return TemplateErrors.Invalid(blockers);
            }

            Result published = template.Publish(draft, clock.GetUtcNow(), tenant.UserId);
            if (published.IsFailure)
            {
                return published.Error;
            }

            audit.RecordBusiness("templates.template.published", nameof(Template), template.Id,
                new { VersionId = draft.Id, draft.Number, ContentHash = TemplateValidation.Hash(draft.Content) });
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            return new Response(template.Id, template.Revision, draft.Id, draft.Number);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/{id:guid}/publish",
                async (Guid id, Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(PublishTemplate))
            .WithSummary("Publica el borrador de una plantilla")
            .WithValidation<Request>()
            .WithMetadata(new PublicIntegration(RequiresIdempotency: true))
            .RequirePermission(TemplatesPermissions.Write);
}

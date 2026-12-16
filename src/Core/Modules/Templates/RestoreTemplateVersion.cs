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

// Copia el contenido de una versión publicada al borrador (reemplaza el actual o crea uno nuevo). No publica nada.
public static class RestoreTemplateVersion
{
    public sealed record Request(int Revision);

    public sealed record Response(Guid Id, int Revision, Guid DraftVersionId, int DraftNumber);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.Revision).GreaterThan(0).WithMessage("La revisión es obligatoria.");
    }

    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
    {
        public async Task<Result<Response>> Handle(Guid id, Guid versionId, Request request, CancellationToken cancellationToken)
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

            TemplateVersion? source = await db.Set<TemplateVersion>().AsNoTracking()
                .SingleOrDefaultAsync(v => v.Id == versionId && v.TemplateId == id, cancellationToken);
            if (source is null)
            {
                return TemplateErrors.VersionNotFound;
            }

            TemplateVersion? draft = await db.LoadDraftAsync(template, cancellationToken);
            Result<TemplateVersion> restored = template.RestoreVersion(source, draft, source.Variables);
            if (restored.IsFailure)
            {
                return restored.Error;
            }

            if (restored.Value != draft)
            {
                db.Set<TemplateVersion>().Add(restored.Value);
            }

            audit.RecordBusiness("templates.version.restored", nameof(Template), template.Id,
                new { SourceVersionId = source.Id, SourceNumber = source.Number, DraftVersionId = restored.Value.Id });
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            return new Response(template.Id, template.Revision, restored.Value.Id, restored.Value.Number);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/{id:guid}/versions/{versionId:guid}/restore",
                async (Guid id, Guid versionId, Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, versionId, request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(RestoreTemplateVersion))
            .WithSummary("Copia una versión publicada al borrador")
            .WithValidation<Request>()
            .RequirePermission(TemplatesPermissions.Write);
}

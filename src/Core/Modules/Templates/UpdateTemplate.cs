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

// Guarda el nombre, la descripción y el contenido. El contenido va al borrador; si la plantilla solo tiene la versión
// publicada, crea el borrador n+1. Si el contenido no cambió no se crea un borrador. `Revision` es la que vio quien
// edita: si otra persona guardó antes, responde 409.
public static class UpdateTemplate
{
    public sealed record Request(
        int Revision, string Name, string? Description, string Subject, string Html, string? Text, string? SampleData)
        : ITemplateDetailsRequest, ITemplateContentRequest;

    public sealed record Response(
        Guid Id, int Revision, Guid? DraftVersionId, int? DraftNumber, IReadOnlyList<TemplateDiagnostic> Diagnostics);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Revision).GreaterThan(0).WithMessage("La revisión es obligatoria.");
            Include(new TemplateDetailsValidator<Request>());
            Include(new TemplateContentValidator<Request>());
            RuleFor(x => x.Html).Custom((_, context) => TemplateValidation.CheckSyntax(context.InstanceToValidate, context));
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox)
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

            if (template.IsArchived)
            {
                return TemplateErrors.Archived;
            }

            TemplateContent content = request.ToContent();
            TemplateAnalysis analysis = TemplateEngine.Analyze(content);
            if (analysis.SyntaxErrors.Any())
            {
                return TemplateErrors.Invalid(analysis.SyntaxErrors);
            }

            Result renamed = await RenameAsync(db, template, request, cancellationToken);
            if (renamed.IsFailure)
            {
                return renamed.Error;
            }

            TemplateVersion? draft = await db.LoadDraftAsync(template, cancellationToken);
            if (await ContentChangedAsync(db, template, draft, content, cancellationToken))
            {
                Result<TemplateVersion> saved = template.SaveDraft(draft, content, analysis.Variables);
                if (saved.IsFailure)
                {
                    return saved.Error;
                }

                if (saved.Value != draft)
                {
                    db.Set<TemplateVersion>().Add(saved.Value);
                }

                draft = saved.Value;
            }

            try
            {
                await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (TemplateValidation.IsNameConflict(exception))
            {
                return TemplateErrors.NameTaken;
            }

            return new Response(template.Id, template.Revision, draft?.Id, draft?.Number, analysis.Diagnostics);
        }

        private static async Task<Result> RenameAsync(AppDbContext db, Template template, Request request, CancellationToken cancellationToken)
        {
            string name = request.Name.Trim();
            string? description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            if (name == template.Name && description == template.Description)
            {
                return Result.Success();
            }

            if (name != template.Name &&
                await db.Set<Template>().AnyAsync(t => t.Name == name && t.Id != template.Id, cancellationToken))
            {
                return TemplateErrors.NameTaken;
            }

            return template.Rename(name, description);
        }

        // Se compara con el borrador o, si no hay, con la versión publicada.
        private static async Task<bool> ContentChangedAsync(
            AppDbContext db, Template template, TemplateVersion? draft, TemplateContent content, CancellationToken cancellationToken)
        {
            TemplateContent? saved = draft?.Content;
            if (saved is null && template.PublishedVersionId is { } publishedId)
            {
                saved = await db.Set<TemplateVersion>().AsNoTracking()
                    .Where(v => v.Id == publishedId)
                    .Select(v => new TemplateContent(v.Subject, v.Html, v.Text, v.SampleData))
                    .SingleAsync(cancellationToken);
            }

            return saved != content.Normalize();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPut(
                "/{id:guid}",
                async (Guid id, Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(UpdateTemplate))
            .WithSummary("Guarda los datos y el borrador de una plantilla")
            .WithValidation<Request>()
            .WithMetadata(new PublicIntegration())
            .RequirePermission(TemplatesPermissions.Write);
}

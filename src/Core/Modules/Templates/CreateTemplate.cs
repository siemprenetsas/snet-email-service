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

// Crea una plantilla con su borrador v1. La sintaxis debe ser válida; las advertencias (variables desconocidas,
// falta el enlace de desuscripción...) se devuelven para mostrarlas, pero no impiden guardar.
public static class CreateTemplate
{
    public sealed record Request(string Name, string? Description, string Subject, string Html, string? Text, string? SampleData)
        : ITemplateDetailsRequest, ITemplateContentRequest;

    public sealed record Response(Guid Id, int Revision, Guid DraftVersionId, IReadOnlyList<TemplateDiagnostic> Diagnostics);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            Include(new TemplateDetailsValidator<Request>());
            Include(new TemplateContentValidator<Request>());
            RuleFor(x => x.Html).Custom((_, context) => TemplateValidation.CheckSyntax(context.InstanceToValidate, context));
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
    {
        public async Task<Result<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            AppDbContext db = outbox.DbContext;
            TemplateContent content = request.ToContent();
            TemplateAnalysis analysis = TemplateEngine.Analyze(content);
            if (analysis.SyntaxErrors.Any())
            {
                return TemplateErrors.Invalid(analysis.SyntaxErrors);
            }

            Result<(Template Template, TemplateVersion Draft)> created =
                Template.Create(request.Name, request.Description, content, analysis.Variables);
            if (created.IsFailure)
            {
                return created.Error;
            }

            (Template template, TemplateVersion draft) = created.Value;
            string name = template.Name;
            if (await db.Set<Template>().AnyAsync(t => t.Name == name, cancellationToken))
            {
                return TemplateErrors.NameTaken;
            }

            db.Set<Template>().Add(template);
            db.Set<TemplateVersion>().Add(draft);
            audit.RecordBusiness("templates.template.created", nameof(Template), template.Id, new { DraftVersionId = draft.Id });
            try
            {
                await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (TemplateValidation.IsNameConflict(exception))
            {
                return TemplateErrors.NameTaken;
            }

            return new Response(template.Id, template.Revision, draft.Id, analysis.Diagnostics);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken))
                    .ToHttpResult(response => TypedResults.Created($"/api/v1/templates/{response.Id}", response)))
            .WithName(nameof(CreateTemplate))
            .WithSummary("Crea una plantilla con su primer borrador")
            .WithValidation<Request>()
            .WithMetadata(new PublicIntegration(RequiresIdempotency: true))
            .RequirePermission(TemplatesPermissions.Write);
}

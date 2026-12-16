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

namespace Core.Modules.Templates;

// Vista previa de una versión guardada: por defecto el borrador o, si no hay, la publicada. Usa los datos de ejemplo
// de la versión salvo que la solicitud traiga otros.
public static class RenderTemplatePreview
{
    public sealed record Request(Guid? VersionId, string? SampleData);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator() =>
            RuleFor(x => x.SampleData)
                .MaximumLength(TemplateContent.SampleDataMaxLength).WithMessage("Los datos de ejemplo admiten máximo 32 KB.")
                .Must(json => TemplateModel.TryParseSample(json, out _))
                .WithMessage($"Los datos de ejemplo deben ser un objeto JSON con hasta {TemplateModel.SampleDataMaxDepth} niveles.");
    }

    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db, TemplatePreviewRenderer renderer)
    {
        public async Task<Result<TemplatePreview>> Handle(Guid id, Request request, CancellationToken cancellationToken)
        {
            var template = await db.Set<Template>().AsNoTracking()
                .Where(t => t.Id == id)
                .Select(t => new { t.DraftVersionId, t.PublishedVersionId })
                .SingleOrDefaultAsync(cancellationToken);
            if (template is null)
            {
                return TemplateErrors.NotFound;
            }

            Guid? versionId = request.VersionId ?? template.DraftVersionId ?? template.PublishedVersionId;
            TemplateContent? content = await db.Set<TemplateVersion>().AsNoTracking()
                .Where(v => v.Id == versionId && v.TemplateId == id)
                .Select(v => new TemplateContent(v.Subject, v.Html, v.Text, v.SampleData))
                .SingleOrDefaultAsync(cancellationToken);
            if (content is null)
            {
                return TemplateErrors.VersionNotFound;
            }

            return await renderer.RenderAsync(content, request.SampleData ?? content.SampleData, cancellationToken);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/{id:guid}/preview",
                async (Guid id, Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(id, request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(RenderTemplatePreview))
            .WithSummary("Renderiza la vista previa de una versión guardada")
            .WithValidation<Request>()
            .WithMetadata(new PublicIntegration())
            .RequireRateLimiting(RateLimitPolicies.TemplatePreview)
            .RequirePermission(TemplatesPermissions.Read);
}

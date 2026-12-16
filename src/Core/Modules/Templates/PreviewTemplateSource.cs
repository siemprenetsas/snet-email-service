using Core.Modules.Templates.Contracts;
using Core.Shared.Http;

using FluentValidation;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

using Wolverine.Attributes;

namespace Core.Modules.Templates;

// Vista previa del editor: renderiza contenido sin guardar y devuelve sus diagnósticos. Siempre responde 200 (los
// errores de sintaxis o de datos de ejemplo van en los diagnósticos); solo los tamaños se validan antes de parsear.
public static class PreviewTemplateSource
{
    public sealed record Request(string Subject, string Html, string? Text, string? SampleData);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Subject)
                .NotNull().WithMessage("El asunto es obligatorio.")
                .MaximumLength(TemplateContent.SubjectMaxLength)
                .WithMessage($"El asunto admite máximo {TemplateContent.SubjectMaxLength} caracteres.");
            RuleFor(x => x.Html)
                .NotNull().WithMessage("El HTML es obligatorio.")
                .MaximumLength(TemplateContent.HtmlMaxLength).WithMessage("El HTML admite máximo 512 KB.");
            RuleFor(x => x.Text)
                .MaximumLength(TemplateContent.TextMaxLength).WithMessage("El texto admite máximo 256 KB.");
            RuleFor(x => x.SampleData)
                .MaximumLength(TemplateContent.SampleDataMaxLength).WithMessage("Los datos de ejemplo admiten máximo 32 KB.");
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(TemplatePreviewRenderer renderer)
    {
        public Task<TemplatePreview> Handle(Request request, CancellationToken cancellationToken) =>
            renderer.RenderAsync(new TemplateContent(request.Subject, request.Html, request.Text, null), request.SampleData, cancellationToken);
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/preview",
                async Task<Ok<TemplatePreview>> (Request request, Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.Handle(request, cancellationToken)))
            .WithName(nameof(PreviewTemplateSource))
            .WithSummary("Renderiza contenido sin guardar y devuelve sus diagnósticos")
            .WithValidation<Request>()
            .RequireRateLimiting(RateLimitPolicies.TemplatePreview)
            .RequirePermission(TemplatesPermissions.Write);
}

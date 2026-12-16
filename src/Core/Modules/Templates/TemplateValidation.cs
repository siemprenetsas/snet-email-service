using System.Security.Cryptography;
using System.Text;

using Core.Infrastructure.Persistence;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

using Npgsql;

namespace Core.Modules.Templates;

// Contenido que envían los casos de uso que editan o previsualizan una plantilla.
internal interface ITemplateContentRequest
{
    string Subject { get; }

    string Html { get; }

    string? Text { get; }

    string? SampleData { get; }
}

// Tamaños y datos de ejemplo. Se valida antes de parsear: Fluid no limita el costo del parseo.
internal sealed class TemplateContentValidator<T> : AbstractValidator<T>
    where T : ITemplateContentRequest
{
    public TemplateContentValidator()
    {
        RuleFor(x => x.Subject)
            .NotEmpty().WithMessage("El asunto es obligatorio.")
            .MaximumLength(TemplateContent.SubjectMaxLength)
            .WithMessage($"El asunto admite máximo {TemplateContent.SubjectMaxLength} caracteres.");
        RuleFor(x => x.Html)
            .NotEmpty().WithMessage("El HTML es obligatorio.")
            .MaximumLength(TemplateContent.HtmlMaxLength).WithMessage("El HTML admite máximo 512 KB.");
        RuleFor(x => x.Text)
            .MaximumLength(TemplateContent.TextMaxLength).WithMessage("El texto admite máximo 256 KB.");
        RuleFor(x => x.SampleData)
            .MaximumLength(TemplateContent.SampleDataMaxLength).WithMessage("Los datos de ejemplo admiten máximo 32 KB.")
            .Must(json => TemplateModel.TryParseSample(json, out _))
            .WithMessage($"Los datos de ejemplo deben ser un objeto JSON con hasta {TemplateModel.SampleDataMaxDepth} niveles.");
    }
}

internal static class TemplateValidation
{
    public static TemplateContent ToContent(this ITemplateContentRequest request) =>
        new(request.Subject, request.Html, request.Text, request.SampleData);

    // Regla de los casos de uso que guardan: la sintaxis Liquid debe ser válida en cada parte.
    public static void CheckSyntax<T>(T request, ValidationContext<T> context)
        where T : ITemplateContentRequest
    {
        if (request.Subject is null || request.Html is null || request.Subject.Length > TemplateContent.SubjectMaxLength ||
            request.Html.Length > TemplateContent.HtmlMaxLength || request.Text?.Length > TemplateContent.TextMaxLength)
        {
            return;
        }

        foreach (TemplateDiagnostic error in TemplateEngine.Analyze(request.ToContent()).SyntaxErrors)
        {
            context.AddFailure(error.Part.ToString(), TemplateErrors.Describe(error));
        }
    }

    // Huella del contenido publicado para la auditoría (el contenido no se guarda en ella).
    public static string Hash(TemplateContent content) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes($"{content.Subject}\u0000{content.Html}\u0000{content.Text}")));

    // Dos altas o renombres simultáneos con el mismo nombre: el índice único decide.
    public static bool IsNameConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres &&
        postgres.ConstraintName == "ix_templates_tenant_id_name";
}

// Nombre y descripción de los casos de uso que crean o editan una plantilla.
internal interface ITemplateDetailsRequest
{
    string Name { get; }

    string? Description { get; }
}

internal sealed class TemplateDetailsValidator<T> : AbstractValidator<T>
    where T : ITemplateDetailsRequest
{
    public TemplateDetailsValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("El nombre es obligatorio.")
            .MaximumLength(Template.NameMaxLength).WithMessage($"El nombre admite máximo {Template.NameMaxLength} caracteres.");
        RuleFor(x => x.Description)
            .MaximumLength(Template.DescriptionMaxLength)
            .WithMessage($"La descripción admite máximo {Template.DescriptionMaxLength} caracteres.");
    }
}

internal static class TemplateQueries
{
    // Borrador de una plantilla cargada para modificarla (con seguimiento).
    public static async Task<TemplateVersion?> LoadDraftAsync(this AppDbContext db, Template template, CancellationToken cancellationToken) =>
        template.DraftVersionId is { } draftId
            ? await db.Set<TemplateVersion>().SingleAsync(v => v.Id == draftId, cancellationToken)
            : null;
}

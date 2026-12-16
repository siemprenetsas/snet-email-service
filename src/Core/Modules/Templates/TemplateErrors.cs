using Core.Shared;

namespace Core.Modules.Templates;

internal static class TemplateErrors
{
    public static readonly Error NotFound =
        Error.NotFound("templates.template.not_found", "La plantilla no existe.");

    public static readonly Error VersionNotFound =
        Error.NotFound("templates.version.not_found", "La versión no existe.");

    public static readonly Error NameRequired =
        Error.Validation("templates.template.name_required", "El nombre es obligatorio.");

    public static readonly Error NameTooLong =
        Error.Validation("templates.template.name_too_long", $"El nombre admite máximo {Template.NameMaxLength} caracteres.");

    public static readonly Error NameTaken =
        Error.Conflict("templates.template.name_taken", "Ya existe una plantilla con ese nombre.");

    public static readonly Error Archived =
        Error.Conflict("templates.template.archived", "La plantilla está archivada. Reactívala para modificarla.");

    public static readonly Error NotArchived =
        Error.Conflict("templates.template.not_archived", "La plantilla no está archivada.");

    public static readonly Error Stale =
        Error.Conflict("templates.template.stale", "Otra persona modificó la plantilla. Recarga los datos e intenta de nuevo.");

    public static readonly Error NoDraft =
        Error.Conflict("templates.template.no_draft", "La plantilla no tiene un borrador.");

    public static readonly Error OnlyDraft =
        Error.Conflict("templates.template.only_draft", "No se puede descartar el único borrador de una plantilla sin publicar.");

    public static readonly Error NotPublished =
        Error.Conflict("templates.template.not_published", "La plantilla no tiene una versión publicada.");

    public static readonly Error VersionNotDraft =
        Error.Conflict("templates.version.published", "La versión está publicada y no se puede modificar.");

    public static readonly Error VersionNotPublished =
        Error.Conflict("templates.version.not_published", "Solo se pueden restaurar versiones publicadas.");

    public static readonly Error AssetNotFound =
        Error.NotFound("templates.asset.not_found", "La imagen no existe.");

    public static readonly Error AssetRequired =
        Error.Validation("templates.asset.required", "Selecciona una imagen.");

    public static readonly Error AssetUnsupported =
        Error.Validation("templates.asset.unsupported_type", "Solo se admiten imágenes PNG, JPEG, GIF o WebP.");

    public static readonly Error AssetQuotaExceeded =
        Error.Validation("templates.asset.quota_exceeded", "Se alcanzó el espacio para imágenes del tenant. Archiva o reutiliza imágenes.");

    public static Error AssetTooLarge(long maxBytes) =>
        Error.Validation("templates.asset.too_large", $"La imagen supera el máximo de {maxBytes / 1024 / 1024.0:0.#} MB.");

    public static Error RenderFailed(string detail) =>
        Error.Validation("templates.render.failed", $"No se pudo renderizar la plantilla: {detail}");

    // Contenido que no se puede guardar (sintaxis) o publicar (variables desconocidas, contenido prohibido).
    public static Error Invalid(IEnumerable<TemplateDiagnostic> diagnostics) =>
        Error.Validation("templates.template.invalid", string.Join(" ", diagnostics.Take(5).Select(Describe)));

    public static string Describe(TemplateDiagnostic diagnostic)
    {
        string part = diagnostic.Part switch
        {
            TemplatePart.Subject => "Asunto",
            TemplatePart.Html => "HTML",
            TemplatePart.Text => "Texto",
            _ => "Datos de ejemplo",
        };
        string position = diagnostic.Line is { } line ? $", línea {line}, columna {diagnostic.Column}" : string.Empty;
        return $"{part}{position}: {diagnostic.Message}";
    }
}

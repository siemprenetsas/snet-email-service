using System.Text.Json.Serialization;

namespace Core.Modules.Templates;

public enum TemplatePart
{
    Subject,
    Html,
    Text,
    SampleData,
}

public enum DiagnosticSeverity
{
    // Impide guardar (sintaxis) o publicar (variables desconocidas, contenido prohibido).
    Error,

    // Solo informa en el editor y en la vista previa.
    Warning,
}

// Problema detectado en el contenido de una plantilla. Line y Column empiezan en 1.
public sealed record TemplateDiagnostic(
    DiagnosticSeverity Severity, TemplatePart Part, string Code, string Message, int? Line = null, int? Column = null)
{
    // Los errores que bloquean guardar: la plantilla no se puede parsear.
    [JsonIgnore]
    public bool IsSyntax => Code == TemplateDiagnosticCodes.Syntax;
}

public static class TemplateDiagnosticCodes
{
    public const string Syntax = "syntax";
    public const string UnknownVariable = "unknown_variable";
    public const string UnsupportedTag = "unsupported_tag";
    public const string ForbiddenContent = "forbidden_content";
    public const string SampleData = "sample_data";
    public const string RenderFailed = "render_failed";
    public const string Size = "size";
    public const string MissingUnsubscribe = "missing_unsubscribe";
}

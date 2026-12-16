namespace Core.Modules.Templates;

// Contenido editable de una versión. SampleData es un objeto JSON con los datos de ejemplo de la vista previa.
internal sealed record TemplateContent(string Subject, string Html, string? Text, string? SampleData)
{
    public const int SubjectMaxLength = 500;
    public const int HtmlMaxLength = 512 * 1024;
    public const int TextMaxLength = 256 * 1024;
    public const int SampleDataMaxLength = 32 * 1024;

    // Forma en que se guarda: asunto sin espacios en los extremos y partes opcionales vacías como null.
    public TemplateContent Normalize() => new(
        Subject.Trim(),
        Html,
        string.IsNullOrWhiteSpace(Text) ? null : Text,
        string.IsNullOrWhiteSpace(SampleData) ? null : SampleData);
}

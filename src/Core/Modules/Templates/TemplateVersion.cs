using Core.Shared;

namespace Core.Modules.Templates;

// Una versión de una plantilla (asunto, HTML y texto). Mientras es borrador se edita; al publicarse queda inmutable
// y las campañas y los mensajes la referencian (ver skill `email-templates`). El contenido no entra en el diff de
// auditoría (puede pesar cientos de KB): la acción de negocio registra su hash.
internal sealed class TemplateVersion : AuditableEntity, ITenantOwned
{
    private TemplateVersion()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid TemplateId { get; private set; }

    public int Number { get; private set; }

    public TemplateVersionStatus Status { get; private set; }

    public string Subject { get; private set; } = null!;

    [AuditIgnore]
    public string Html { get; private set; } = null!;

    [AuditIgnore]
    public string? Text { get; private set; }

    [AuditIgnore]
    public string? SampleData { get; private set; }

    // Rutas de variables que usa el contenido (contact.first_name, custom.order_id...), calculadas al guardar.
    public string[] Variables { get; private set; } = [];

    public DateTimeOffset? PublishedAt { get; private set; }

    public Guid? PublishedBy { get; private set; }

    public bool IsDraft => Status == TemplateVersionStatus.Draft;

    public TemplateContent Content => new(Subject, Html, Text, SampleData);

    internal static TemplateVersion Draft(Guid templateId, int number, TemplateContent content, string[] variables)
    {
        var version = new TemplateVersion { TemplateId = templateId, Number = number, Status = TemplateVersionStatus.Draft };
        version.Apply(content, variables);
        return version;
    }

    internal Result Update(TemplateContent content, string[] variables)
    {
        if (!IsDraft)
        {
            return TemplateErrors.VersionNotDraft;
        }

        Apply(content, variables);
        return Result.Success();
    }

    internal Result Publish(DateTimeOffset now, Guid? userId)
    {
        if (!IsDraft)
        {
            return TemplateErrors.VersionNotDraft;
        }

        Status = TemplateVersionStatus.Published;
        PublishedAt = now;
        PublishedBy = userId;
        return Result.Success();
    }

    private void Apply(TemplateContent content, string[] variables)
    {
        Subject = content.Subject.Trim();
        Html = content.Html;
        Text = string.IsNullOrWhiteSpace(content.Text) ? null : content.Text;
        SampleData = string.IsNullOrWhiteSpace(content.SampleData) ? null : content.SampleData;
        Variables = variables;
    }
}

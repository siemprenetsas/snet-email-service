using Core.Shared;

namespace Core.Modules.Templates;

// Plantilla de email (ver skill `email-templates`). Tiene como máximo un borrador editable y una versión publicada
// vigente; las versiones publicadas anteriores se conservan para el historial y los envíos que las referencian.
// `Revision` aumenta con cada cambio: quien edita o publica envía la que vio y, si otra persona cambió la plantilla
// entretanto, la operación responde conflicto en vez de pisar el trabajo ajeno.
internal sealed class Template : AuditableEntity, ITenantOwned
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 1000;

    private Template()
    {
    }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; } = null!;

    public string? Description { get; private set; }

    public TemplateStatus Status { get; private set; }

    public int Revision { get; private set; }

    // Último número de versión asignado (los borradores nuevos toman el siguiente).
    public int LatestNumber { get; private set; }

    public Guid? DraftVersionId { get; private set; }

    public Guid? PublishedVersionId { get; private set; }

    public int? PublishedNumber { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public bool IsArchived => Status == TemplateStatus.Archived;

    // Crea la plantilla con su borrador v1.
    public static Result<(Template Template, TemplateVersion Draft)> Create(
        string name, string? description, TemplateContent content, string[] variables)
    {
        var template = new Template { Status = TemplateStatus.Active, Revision = 1, LatestNumber = 1 };
        Result details = template.SetDetails(name, description);
        if (details.IsFailure)
        {
            return details.Error;
        }

        TemplateVersion draft = TemplateVersion.Draft(template.Id, 1, content, variables);
        template.DraftVersionId = draft.Id;
        return (template, draft);
    }

    public Result EnsureRevision(int revision) => revision == Revision ? Result.Success() : TemplateErrors.Stale;

    public Result Rename(string name, string? description)
    {
        if (IsArchived)
        {
            return TemplateErrors.Archived;
        }

        Result result = SetDetails(name, description);
        if (result.IsSuccess)
        {
            Touch();
        }

        return result;
    }

    // Guarda el contenido en el borrador. Sin borrador (la plantilla está publicada), crea el borrador n+1.
    // Devuelve la versión borrador; si es nueva, quien llama la agrega al contexto.
    public Result<TemplateVersion> SaveDraft(TemplateVersion? currentDraft, TemplateContent content, string[] variables)
    {
        if (IsArchived)
        {
            return TemplateErrors.Archived;
        }

        Result<TemplateVersion> draft = ResolveDraft(currentDraft, content, variables);
        if (draft.IsSuccess)
        {
            Touch();
        }

        return draft;
    }

    public Result Publish(TemplateVersion draft, DateTimeOffset now, Guid? userId)
    {
        if (IsArchived)
        {
            return TemplateErrors.Archived;
        }

        if (DraftVersionId is null || draft.Id != DraftVersionId)
        {
            return TemplateErrors.NoDraft;
        }

        Result published = draft.Publish(now, userId);
        if (published.IsFailure)
        {
            return published;
        }

        PublishedVersionId = draft.Id;
        PublishedNumber = draft.Number;
        DraftVersionId = null;
        Touch();
        return Result.Success();
    }

    // Quien llama elimina la versión borrador del contexto.
    public Result DiscardDraft(TemplateVersion draft)
    {
        if (IsArchived)
        {
            return TemplateErrors.Archived;
        }

        if (DraftVersionId is null || draft.Id != DraftVersionId)
        {
            return TemplateErrors.NoDraft;
        }

        if (PublishedVersionId is null)
        {
            return TemplateErrors.OnlyDraft;
        }

        // Los números no se reutilizan: el historial y la auditoría siguen apuntando a una sola versión por número.
        DraftVersionId = null;
        Touch();
        return Result.Success();
    }

    // Copia una versión publicada al borrador (el actual o uno nuevo).
    public Result<TemplateVersion> RestoreVersion(TemplateVersion source, TemplateVersion? currentDraft, string[] variables)
    {
        if (source.TemplateId != Id)
        {
            return TemplateErrors.VersionNotFound;
        }

        if (source.IsDraft)
        {
            return TemplateErrors.VersionNotPublished;
        }

        return SaveDraft(currentDraft, source.Content, variables);
    }

    public Result Archive(DateTimeOffset now)
    {
        if (IsArchived)
        {
            return TemplateErrors.Archived;
        }

        Status = TemplateStatus.Archived;
        ArchivedAt = now;
        Touch();
        return Result.Success();
    }

    public Result Unarchive()
    {
        if (!IsArchived)
        {
            return TemplateErrors.NotArchived;
        }

        Status = TemplateStatus.Active;
        ArchivedAt = null;
        Touch();
        return Result.Success();
    }

    private Result<TemplateVersion> ResolveDraft(TemplateVersion? currentDraft, TemplateContent content, string[] variables)
    {
        if (DraftVersionId is not null)
        {
            if (currentDraft is null || currentDraft.Id != DraftVersionId)
            {
                return TemplateErrors.NoDraft;
            }

            Result updated = currentDraft.Update(content, variables);
            return updated.IsSuccess ? currentDraft : updated.Error;
        }

        LatestNumber++;
        TemplateVersion draft = TemplateVersion.Draft(Id, LatestNumber, content, variables);
        DraftVersionId = draft.Id;
        return draft;
    }

    private Result SetDetails(string name, string? description)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return TemplateErrors.NameRequired;
        }

        if (trimmed.Length > NameMaxLength)
        {
            return TemplateErrors.NameTooLong;
        }

        Name = trimmed;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        return Result.Success();
    }

    private void Touch() => Revision++;
}

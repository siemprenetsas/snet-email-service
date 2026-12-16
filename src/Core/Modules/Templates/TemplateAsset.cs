using Core.Shared;

namespace Core.Modules.Templates;

// Imagen subida para usar en las plantillas. Vive en el almacén público (CDN) con una clave aleatoria: los correos
// enviados la referencian por URL, así que archivarla solo la oculta de la biblioteca (el borrado físico llega con
// la retención de F8).
internal sealed class TemplateAsset : AuditableEntity, ITenantOwned
{
    public const int FileNameMaxLength = 255;

    private TemplateAsset()
    {
    }

    public Guid TenantId { get; private set; }

    public string StorageKey { get; private set; } = null!;

    public string Url { get; private set; } = null!;

    // Nombre original, solo para mostrar.
    public string FileName { get; private set; } = null!;

    public string ContentType { get; private set; } = null!;

    public long Size { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public static TemplateAsset Create(string storageKey, Uri url, string fileName, string contentType, long size)
    {
        string name = Path.GetFileName(fileName ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            name = "imagen";
        }

        return new TemplateAsset
        {
            StorageKey = storageKey,
            Url = url.ToString(),
            FileName = name.Length > FileNameMaxLength ? name[..FileNameMaxLength] : name,
            ContentType = contentType,
            Size = size,
        };
    }

    public Result Archive(DateTimeOffset now)
    {
        if (ArchivedAt is not null)
        {
            return Error.Conflict("templates.asset.archived", "La imagen ya está archivada.");
        }

        ArchivedAt = now;
        return Result.Success();
    }
}

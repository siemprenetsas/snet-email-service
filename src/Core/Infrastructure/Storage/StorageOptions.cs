using Microsoft.Extensions.Options;

namespace Core.Infrastructure.Storage;

internal enum StorageProvider
{
    // Disco local: desarrollo, tests y compose local. La Api sirve el almacén público en /media.
    Local,

    // Amazon S3 (o un servicio S3-compatible con ServiceUrl). Producción.
    S3,
}

// Configuración del almacenamiento (sección `Storage`). Las credenciales de AWS no van aquí: salen de la cadena
// estándar del SDK (variables AWS_ACCESS_KEY_ID/AWS_SECRET_ACCESS_KEY o el rol de la máquina).
internal sealed class StorageOptions
{
    public const string SectionName = "Storage";

    public StorageProvider Provider { get; set; } = StorageProvider.Local;

    public PublicStoreOptions Public { get; set; } = new();

    public PrivateStoreOptions Private { get; set; } = new();

    public LocalStoreOptions Local { get; set; } = new();

    public S3StoreOptions S3 { get; set; } = new();

    // Origen del CDN (esquema://host[:puerto]) para la CSP de la SPA.
    public string? PublicOrigin =>
        Uri.TryCreate(Public.BaseUrl, UriKind.Absolute, out Uri? uri) ? uri.GetLeftPart(UriPartial.Authority) : null;
}

internal sealed class PublicStoreOptions
{
    // Bucket privado que sirve el CDN (solo S3).
    public string? Bucket { get; set; }

    // URL base pública: el dominio del CDN (https://media.ejemplo.com) o, en local, {app}/media.
    public string BaseUrl { get; set; } = "http://localhost:5173/media";
}

internal sealed class PrivateStoreOptions
{
    public string? Bucket { get; set; }
}

internal sealed class LocalStoreOptions
{
    // Carpeta raíz. Relativa al directorio de trabajo si no es absoluta.
    public string RootPath { get; set; } = "storage";
}

internal sealed class S3StoreOptions
{
    // Región de AWS de los buckets (us-east-1, sa-east-1...).
    public string? Region { get; set; }

    // Solo para un servicio S3-compatible distinto de AWS. Activa el direccionamiento por ruta.
    public string? ServiceUrl { get; set; }
}

internal sealed class StorageOptionsValidator : IValidateOptions<StorageOptions>
{
    public ValidateOptionsResult Validate(string? name, StorageOptions options)
    {
        List<string> errors = [];
        if (!Uri.TryCreate(options.Public.BaseUrl, UriKind.Absolute, out Uri? baseUrl) ||
            (baseUrl.Scheme != Uri.UriSchemeHttps && baseUrl.Scheme != Uri.UriSchemeHttp))
        {
            errors.Add("Storage:Public:BaseUrl debe ser una URL http(s) absoluta.");
        }

        if (options.Provider == StorageProvider.S3)
        {
            if (string.IsNullOrWhiteSpace(options.S3.Region))
            {
                errors.Add("Storage:S3:Region es obligatorio con el proveedor S3.");
            }

            if (string.IsNullOrWhiteSpace(options.Public.Bucket) || string.IsNullOrWhiteSpace(options.Private.Bucket))
            {
                errors.Add("Storage:Public:Bucket y Storage:Private:Bucket son obligatorios con el proveedor S3.");
            }

            if (baseUrl is not null && baseUrl.Scheme != Uri.UriSchemeHttps)
            {
                errors.Add("Storage:Public:BaseUrl debe usar https con el proveedor S3.");
            }

            if (options.S3.ServiceUrl is { Length: > 0 } service && !Uri.TryCreate(service, UriKind.Absolute, out _))
            {
                errors.Add("Storage:S3:ServiceUrl debe ser una URL absoluta.");
            }
        }
        else if (string.IsNullOrWhiteSpace(options.Local.RootPath))
        {
            errors.Add("Storage:Local:RootPath es obligatorio con el proveedor Local.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}

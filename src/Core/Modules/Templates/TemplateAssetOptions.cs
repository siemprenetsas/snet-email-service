using System.ComponentModel.DataAnnotations;

namespace Core.Modules.Templates;

// Límites de las imágenes de plantillas (sección `Templates:Assets`). La cuota por tenant evita que el CDN se use
// como alojamiento gratuito: cuenta también las imágenes archivadas, que siguen publicadas.
internal sealed class TemplateAssetOptions
{
    public const string SectionName = "Templates:Assets";

    // Tope del cuerpo multipart; MaxFileBytes no puede superarlo.
    public const long UploadLimitBytes = 10 * 1024 * 1024;

    [Range(1, UploadLimitBytes)]
    public long MaxFileBytes { get; set; } = 2 * 1024 * 1024;

    [Range(1, long.MaxValue)]
    public long TenantQuotaBytes { get; set; } = 200L * 1024 * 1024;
}

// Formatos admitidos, reconocidos por la firma del archivo y no por la extensión ni el content type del cliente.
// SVG queda fuera: puede llevar scripts.
internal static class ImageFormats
{
    public const int HeaderLength = 12;

    public static (string ContentType, string Extension)? Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith((byte[])[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return ("image/png", ".png");
        }

        if (header.StartsWith((byte[])[0xFF, 0xD8, 0xFF]))
        {
            return ("image/jpeg", ".jpg");
        }

        if (header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8))
        {
            return ("image/gif", ".gif");
        }

        if (header.Length >= HeaderLength && header.StartsWith("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
        {
            return ("image/webp", ".webp");
        }

        return null;
    }
}

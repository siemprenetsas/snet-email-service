using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Core.Infrastructure.Storage;

// Claves de objetos generadas por el servidor: nunca incluyen el nombre que envía el usuario (path traversal).
internal static partial class StorageKeys
{
    // Almacén público: "{module}/{yyyy}/{MM}/{token}{ext}". Sin tenantId: la URL llega a los destinatarios.
    // El token tiene 128 bits aleatorios, así que las URLs no se pueden enumerar.
    public static string Public(string module, string extension, DateTimeOffset now) =>
        $"{module}/{now:yyyy}/{now:MM}/{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))}{extension}";

    // Almacén privado: "{tenantId}/{module}/{yyyy}/{MM}/{guid}{ext}" (ver skill `file-storage`).
    public static string Private(Guid tenantId, string module, string extension, DateTimeOffset now) =>
        $"{tenantId}/{module}/{now:yyyy}/{now:MM}/{Guid.CreateVersion7():N}{extension}";

    // Formato válido: segmentos de minúsculas, dígitos, guion y guion bajo; la extensión al final.
    public static bool IsValid(string key) => KeyPattern().IsMatch(key) && !key.Contains("..", StringComparison.Ordinal);

    [GeneratedRegex(@"^[a-z0-9][a-z0-9_\-]*(/[a-z0-9_\-]+)*(\.[a-z0-9]{1,8})?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex KeyPattern();
}

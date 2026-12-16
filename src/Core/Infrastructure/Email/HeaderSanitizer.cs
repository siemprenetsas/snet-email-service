namespace Core.Infrastructure.Email;

// Inyección de headers: ningún valor que termine en un header (asunto, destinatario, nombres) admite CR/LF.
internal static class HeaderSanitizer
{
    public static string Ensure(string value, string field)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Contains('\r', StringComparison.Ordinal) || value.Contains('\n', StringComparison.Ordinal))
        {
            throw new ArgumentException($"El campo {field} no admite saltos de línea.", field);
        }

        return value;
    }
}

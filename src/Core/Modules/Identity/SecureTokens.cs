using System.Security.Cryptography;
using System.Text;

namespace Core.Modules.Identity;

// Tokens aleatorios (invitaciones, código de setup) y su hash SHA-256. La comparación es en tiempo constante.
internal static class SecureTokens
{
    // Sin caracteres ambiguos (0/O, 1/I/L) para el código que se copia a mano.
    private const string SetupAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string Generate() => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    // 20 caracteres en 4 grupos: ABCDE-FGHJK-MNPQR-STUVW (~99 bits).
    public static string GenerateSetupCode()
    {
        string raw = RandomNumberGenerator.GetString(SetupAlphabet, 20);
        return string.Join('-', raw.Chunk(5).Select(chunk => new string(chunk)));
    }

    public static string NormalizeSetupCode(string code) =>
        new((code ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static bool Matches(string token, string expectedHash) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Hash(token)),
            Encoding.ASCII.GetBytes(expectedHash));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

internal static class EmailAddresses
{
    // Trim + minúsculas: el email identifica al usuario y a la invitación sin depender de mayúsculas.
    public static string Normalize(string email) => (email ?? string.Empty).Trim().ToLowerInvariant();
}

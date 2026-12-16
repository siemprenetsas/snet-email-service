using System.ComponentModel.DataAnnotations;

namespace Core.Infrastructure.Auth;

// Límite de la policy `auth` por IP (sección `RateLimiting:Auth`).
public sealed class AuthRateLimitOptions
{
    public const string SectionName = "RateLimiting:Auth";

    [Range(1, 100_000)]
    public int PermitLimit { get; set; } = 10;

    [Range(1, 3600)]
    public int WindowSeconds { get; set; } = 60;
}

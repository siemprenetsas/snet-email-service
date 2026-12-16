using Microsoft.AspNetCore.Identity;

namespace Core.Modules.Identity;

// Usuario global (ASP.NET Core Identity). La pertenencia a tenants son membresías. Los cambios del usuario
// se auditan como eventos de seguridad (login, contraseña), no con el diff de entidades.
internal sealed class User : IdentityUser<Guid>
{
    public const int DisplayNameMaxLength = 150;
    public const int EmailMaxLength = 256;

    private User()
    {
    }

    public string DisplayName { get; private set; } = null!;

    public PlatformRole PlatformRole { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsSuperAdmin => PlatformRole == PlatformRole.SuperAdmin;

    // El email llega verificado: por la invitación (el enlace llegó a ese buzón) o por el setup inicial.
    public static User Create(string email, string displayName, PlatformRole platformRole, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        UserName = email,
        Email = email,
        EmailConfirmed = true,
        DisplayName = displayName.Trim(),
        PlatformRole = platformRole,
        CreatedAt = now,
    };
}

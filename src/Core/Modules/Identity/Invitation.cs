using Core.Shared;

namespace Core.Modules.Identity;

// Invitación a un tenant. El token viaja solo en el enlace del correo; aquí se guarda su hash.
internal sealed class Invitation : AuditableEntity, ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private Invitation()
    {
    }

    public Guid TenantId { get; private set; }

    public string Email { get; private set; } = null!;

    public TenantRole Role { get; private set; }

    [AuditIgnore]
    public string TokenHash { get; private set; } = null!;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? AcceptedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    // Devuelve la invitación y el token en claro (solo para el enlace del correo).
    public static (Invitation Invitation, string Token) Create(Guid tenantId, string email, TenantRole role, DateTimeOffset now)
    {
        string token = SecureTokens.Generate();
        var invitation = new Invitation
        {
            TenantId = tenantId,
            Email = EmailAddresses.Normalize(email),
            Role = role,
            TokenHash = SecureTokens.Hash(token),
            ExpiresAt = now.Add(Lifetime),
        };
        return (invitation, token);
    }

    public InvitationStatus StatusAt(DateTimeOffset now) =>
        AcceptedAt is not null ? InvitationStatus.Accepted
        : RevokedAt is not null ? InvitationStatus.Revoked
        : now >= ExpiresAt ? InvitationStatus.Expired
        : InvitationStatus.Pending;

    public Result Accept(DateTimeOffset now)
    {
        if (StatusAt(now) != InvitationStatus.Pending)
        {
            return IdentityErrors.InvitationNotPending;
        }

        AcceptedAt = now;
        return Result.Success();
    }

    public Result Revoke(DateTimeOffset now)
    {
        if (StatusAt(now) != InvitationStatus.Pending)
        {
            return IdentityErrors.InvitationNotPending;
        }

        RevokedAt = now;
        return Result.Success();
    }
}

internal enum InvitationStatus
{
    Pending,
    Accepted,
    Revoked,
    Expired,
}

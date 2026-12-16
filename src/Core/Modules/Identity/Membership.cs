using Core.Shared;

namespace Core.Modules.Identity;

// Pertenencia de un usuario a un tenant, con su rol.
internal sealed class Membership : AuditableEntity, ITenantOwned
{
    private Membership()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public TenantRole Role { get; private set; }

    public static Membership Create(Guid tenantId, Guid userId, TenantRole role) =>
        new() { TenantId = tenantId, UserId = userId, Role = role };

    // `adminCount`: administradores actuales del tenant. Nunca puede quedar sin Admin.
    public Result ChangeRole(TenantRole role, int adminCount)
    {
        if (Role == TenantRole.Admin && role != TenantRole.Admin && adminCount <= 1)
        {
            return IdentityErrors.LastAdmin;
        }

        Role = role;
        return Result.Success();
    }

    public Result EnsureCanBeRemoved(int adminCount) =>
        Role == TenantRole.Admin && adminCount <= 1 ? IdentityErrors.LastAdmin : Result.Success();
}

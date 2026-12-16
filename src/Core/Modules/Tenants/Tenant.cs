using Core.Shared;

namespace Core.Modules.Tenants;

// Organización cliente. Es una entidad de plataforma (no ITenantOwned): la gestiona el SuperAdmin.
internal sealed class Tenant : AuditableEntity
{
    public const int NameMaxLength = 200;

    private Tenant()
    {
    }

    public string Name { get; private set; } = null!;

    public TenantStatus Status { get; private set; }

    public Guid PlanId { get; private set; }

    public bool IsActive => Status == TenantStatus.Active;

    public static Result<Tenant> Create(string name, Guid planId)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return TenantErrors.NameRequired;
        }

        if (trimmed.Length > NameMaxLength)
        {
            return TenantErrors.NameTooLong;
        }

        return new Tenant { Name = trimmed, PlanId = planId, Status = TenantStatus.Active };
    }
}

using Core.Shared;

namespace IntegrationTests.Infrastructure;

// Contexto fijo para los DbContext que crean los tests fuera de una petición.
internal sealed class FixedTenantContext(Guid? tenantId) : ITenantContext
{
    public Guid? TenantId { get; } = tenantId;

    public Guid? UserId => null;

    public Guid? ImpersonatorId => null;

    public bool IsAuthenticated => false;

    public bool HasPermission(string permission) => false;
}

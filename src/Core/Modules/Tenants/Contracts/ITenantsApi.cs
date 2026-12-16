namespace Core.Modules.Tenants.Contracts;

// Lo que otros módulos pueden saber de un tenant.
public interface ITenantsApi
{
    Task<TenantInfo?> GetAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, TenantInfo>> GetManyAsync(IReadOnlyCollection<Guid> tenantIds, CancellationToken cancellationToken);
}

public sealed record TenantInfo(Guid Id, string Name, bool IsActive);

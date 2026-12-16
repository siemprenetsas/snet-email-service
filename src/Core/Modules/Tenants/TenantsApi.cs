using Core.Infrastructure.Persistence;
using Core.Modules.Tenants.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Core.Modules.Tenants;

internal sealed class TenantsApi(AppDbContext db) : ITenantsApi
{
    public Task<TenantInfo?> GetAsync(Guid tenantId, CancellationToken cancellationToken) =>
        db.Set<Tenant>()
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new TenantInfo(t.Id, t.Name, t.Status == TenantStatus.Active))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, TenantInfo>> GetManyAsync(
        IReadOnlyCollection<Guid> tenantIds,
        CancellationToken cancellationToken) =>
        await db.Set<Tenant>()
            .AsNoTracking()
            .Where(t => tenantIds.Contains(t.Id))
            .Select(t => new TenantInfo(t.Id, t.Name, t.Status == TenantStatus.Active))
            .ToDictionaryAsync(t => t.Id, cancellationToken);
}

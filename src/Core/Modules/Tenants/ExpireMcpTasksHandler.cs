using Core.Infrastructure.Mcp;
using Core.Infrastructure.Messaging;
using Core.Infrastructure.Persistence;
using Core.Shared;

using Microsoft.EntityFrameworkCore;

namespace Core.Modules.Tenants;

public static class ExpireMcpTasksHandler
{
    public static async Task Handle(DailyMaintenance message, AppDbContext db, ITenantContextSetter tenant, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(clock);
        var cutoff = clock.GetUtcNow().AddDays(-7);
        var ids = await db.Set<Tenant>().Select(t => t.Id).ToListAsync(cancellationToken);
        try
        {
            foreach (var id in ids)
            {
                tenant.Set(id);
                await db.Set<McpWork>().Where(t => t.CompletedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
            }
        }
        finally
        {
            tenant.Set(null);
        }
    }
}
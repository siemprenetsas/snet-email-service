using Core.Infrastructure.Messaging;
using Core.Infrastructure.Persistence;

namespace Core.Modules.Audit;

// Worker: mantenimiento diario de las particiones de auditoría.
public static class AuditMaintenanceHandler
{
    public static Task Handle(
        DailyMaintenance message,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return AuditPartitions.EnsureAsync(db, clock.GetUtcNow(), cancellationToken);
    }
}

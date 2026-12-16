using Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Core.Modules.Tenants;

// MigrationService: siembra el plan "Básico" si no existe (idempotente).
internal sealed class PlansSeeder(AppDbContext db) : IDatabaseInitializer
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (await db.Set<Plan>().AnyAsync(p => p.Code == Plan.BasicCode, cancellationToken))
        {
            return;
        }

        db.Set<Plan>().Add(Plan.Create(Plan.BasicCode, "Básico", monthlyEmailQuota: 10_000, maxSendRatePerMinute: 60));
        await db.SaveChangesAsync(cancellationToken);
    }
}

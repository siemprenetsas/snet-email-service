using System.Globalization;

using Core.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace Core.Modules.Audit;

// Particiones mensuales de `audit_entries` y `api_request_log` (ver skill `migrations`). Idempotente: crea la del mes actual y las
// de los próximos meses si faltan. Las filas fuera de rango caen en la partición DEFAULT de respaldo; la
// retención (DROP de particiones viejas) llega en F8.
internal static class AuditPartitions
{
    public const int MonthsAhead = 3;

    public static async Task EnsureAsync(AppDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var month = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        for (int i = 0; i <= MonthsAhead; i++)
        {
            DateTimeOffset from = month.AddMonths(i);
            DateTimeOffset to = from.AddMonths(1);

            // Nombres y límites salen de fechas calculadas aquí, nunca de datos externos.
            foreach (string table in new[] { AuditEntryConfiguration.TableName, "api_request_log" })
            {
                string sql = string.Create(
                    CultureInfo.InvariantCulture,
                    $"""
                    CREATE TABLE IF NOT EXISTS {table}_y{from:yyyy}m{from:MM}
                    PARTITION OF {table}
                    FOR VALUES FROM ('{from:yyyy-MM-dd}T00:00:00Z') TO ('{to:yyyy-MM-dd}T00:00:00Z');
                    """);
                await db.Database.ExecuteSqlRawAsync(sql, cancellationToken);
            }
        }
    }
}

// MigrationService: asegura las particiones en cada despliegue.
internal sealed class AuditPartitionsInitializer(AppDbContext db, TimeProvider clock) : IDatabaseInitializer
{
    public Task InitializeAsync(CancellationToken cancellationToken) =>
        AuditPartitions.EnsureAsync(db, clock.GetUtcNow(), cancellationToken);
}
using System.Diagnostics;
using JasperFx.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Core.Infrastructure.Persistence;

// Lo usa solo el MigrationService. Aplica las migraciones de EF Core (crea la base si no existe) durante el arranque del host y, cuando el host
// terminó de arrancar, lo detiene. Se registra antes que la mensajería para que el orden sea:
//   1. migraciones de EF  2. provisión de Wolverine (inbox, outbox, colas)  3. runtime de Wolverine.
// Api y Worker esperan a que este proceso termine (WaitForCompletion) y no autoprovisionan nada.
internal sealed partial class DatabaseMigrator(
    IServiceProvider serviceProvider,
    IHostApplicationLifetime lifetime,
    ILogger<DatabaseMigrator> logger) : IHostedService
{
    internal const string ActivitySourceName = "Migrations";
    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity("Migrating database", ActivityKind.Client);

        try
        {
            await using var scope = serviceProvider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var strategy = db.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(() => db.Database.MigrateAsync(cancellationToken));

            LogMigrated(logger);

            // Datos semilla, particiones y demás tareas idempotentes de los módulos.
            foreach (IDatabaseInitializer initializer in scope.ServiceProvider.GetServices<IDatabaseInitializer>())
            {
                await initializer.InitializeAsync(cancellationToken);
            }

            // Provisiona inbox, outbox y colas de Wolverine (CreateOrUpdate: nunca borra datos). Se resuelve aquí
            // y no en el constructor porque el host aún se está construyendo cuando se crea este servicio.
            await serviceProvider.GetRequiredService<IHost>().SetupResources(cancellationToken);
            LogMessagingProvisioned(logger);
        }
        catch (Exception ex)
        {
            activity?.AddException(ex);
            throw;
        }

        lifetime.ApplicationStarted.Register(lifetime.StopApplication);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Migraciones aplicadas correctamente")]
    private static partial void LogMigrated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Almacenamiento de mensajería provisionado")]
    private static partial void LogMessagingProvisioned(ILogger logger);
}

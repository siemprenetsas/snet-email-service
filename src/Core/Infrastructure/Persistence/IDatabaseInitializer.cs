namespace Core.Infrastructure.Persistence;

// Tarea idempotente que el MigrationService ejecuta después de las migraciones: datos semilla de referencia,
// particiones, código de setup (ver skill `migrations`). Los módulos registran sus implementaciones.
public interface IDatabaseInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken);
}

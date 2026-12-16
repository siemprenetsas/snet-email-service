using Core.Infrastructure.Tenancy;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Core.Infrastructure.Persistence;

public static class PersistenceExtensions
{
    // Nombre de la base de datos declarada en el AppHost (postgres.AddDatabase("appdb")).
    public const string DatabaseName = "appdb";

    // Registra AppDbContext (sin pool: los interceptores usan servicios del scope, como ITenantContext),
    // nombres snake_case y la instrumentación de Aspire (health check, trazas, métricas).
    // `persistDataProtectionKeys`: la Api y el Worker comparten las claves en la base. El MigrationService no emite
    // cookies ni tokens y arranca antes de que exista la tabla: usa claves en memoria.
    public static IHostApplicationBuilder AddPersistence(
        this IHostApplicationBuilder builder,
        bool persistDataProtectionKeys = true)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddTenancy();
        builder.Services.AddScoped<TenantInterceptor>();
        builder.Services.AddScoped<AuditableInterceptor>();

        // Orden: primero el tenant y las fechas, luego los interceptores de los módulos (auditoría de cambios),
        // que así ven los valores definitivos.
        string? connectionString = builder.Configuration.GetConnectionString(DatabaseName);
        builder.Services.AddDbContext<AppDbContext>((services, options) => options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(services.GetRequiredService<TenantInterceptor>())
            .AddInterceptors(services.GetRequiredService<AuditableInterceptor>())
            .AddInterceptors(services.GetServices<IAppSaveChangesInterceptor>()));

        // Claves de Data Protection en PostgreSQL: las cookies y los tokens sobreviven reinicios y réplicas.
        // Cifrar las claves en reposo queda para F10.
        // Al generar el OpenAPI en build no hay base de datos: las claves quedan en memoria.
        var dataProtection = builder.Services.AddDataProtection().SetApplicationName("email-platform");
        if (persistDataProtectionKeys && !BuildTimeDocument.IsGenerating)
        {
            dataProtection.PersistKeysToDbContext<AppDbContext>();
        }

        // Sin reintentos de EF Core: Wolverine abre transacciones explícitas (outbox), incompatibles con la
        // estrategia de reintentos, y los reintentos de mensajes los gobiernan sus políticas de error.
        builder.EnrichNpgsqlDbContext<AppDbContext>(settings => settings.DisableRetry = true);

        return builder;
    }

    // MigrationService: aplica las migraciones y provisiona la mensajería al arrancar, y luego detiene el host.
    // Debe registrarse antes de AddMessaging para que corra antes de que el runtime de Wolverine arranque.
    public static IHostApplicationBuilder AddDatabaseMigration(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddHostedService<DatabaseMigrator>();

        return builder;
    }
}

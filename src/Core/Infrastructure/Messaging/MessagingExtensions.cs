using Core.Infrastructure.Persistence;
using Core.Infrastructure.Tenancy;
using Core.Shared;
using JasperFx;
using JasperFx.CodeGeneration;
using JasperFx.CodeGeneration.Model;
using JasperFx.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.ErrorHandling;
using Wolverine.Postgresql;

namespace Core.Infrastructure.Messaging;

// Configuración de Wolverine compartida por Api, Worker y MigrationService (ver skill `background-messaging`).
public static class MessagingExtensions
{
    // Cola PostgreSQL que consume el Worker.
    public const string WorkerQueue = "worker";

    // Esquema de las tablas de las colas PostgreSQL (compartido por todos los hosts).
    public const string QueuesSchema = "queues";

    public static IHostApplicationBuilder AddMessaging(this IHostApplicationBuilder builder, MessagingRole role)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Al generar el documento OpenAPI en build el host arranca sin base de datos: la mensajería no participa
        // en la descripción de los endpoints, así que no se registra.
        if (BuildTimeDocument.IsGenerating)
        {
            return builder;
        }

        // La cadena la inyecta Aspire (WithReference).
        string connectionString =
            builder.Configuration.GetConnectionString(PersistenceExtensions.DatabaseName)
            ?? throw new InvalidOperationException(
                $"Falta la cadena de conexión '{PersistenceExtensions.DatabaseName}' para la mensajería.");

        ConfigureCodeGeneration(builder);

        builder.UseWolverine(opts =>
        {
            // Los handlers viven en Core, no en el assembly del host (ni en el de los tests con xUnit v3).
            opts.ApplicationAssembly = typeof(MessagingExtensions).Assembly;

            opts.UsePostgresqlPersistenceAndTransport(
                    connectionString,
                    AppDbContext.WolverineSchema,
                    transportSchema: QueuesSchema)

                // LISTEN/NOTIFY despierta al listener en cuanto llega un mensaje, en vez de esperar al siguiente
                // sondeo. Cuesta una conexión extra de larga duración por proceso.
                .EnableQueueNotifications();

            // El esquema lo provisiona el MigrationService antes de que arranquen Api y Worker.
            opts.AutoBuildMessageStorageOnStartup = AutoCreate.None;

            opts.UseEntityFrameworkCoreTransactions();
            opts.Policies.AutoApplyTransactions();
            opts.Policies.UseDurableLocalQueues();

            // Los eventos levantados con Entity.Raise(...) se publican al guardar, en la misma transacción.
            opts.PublishDomainEventsFromEntityFrameworkCore<Entity, IDomainEvent>(entity => entity.DomainEvents);

            // Todo mensaje se procesa en el Worker: la Api solo publica.
            opts.PublishAllMessages().ToPostgresqlQueue(WorkerQueue);

            // Cada handler ve el tenant con el que se publicó el mensaje (envelope.TenantId).
            opts.Policies.AddMiddleware(typeof(TenantContextMiddleware));

            // Los servicios de los módulos son internos y el contexto de tenant es una sola instancia por scope con
            // dos interfaces (fábricas lambda): el código generado los pide al contenedor del scope, así comparten
            // el mismo AppDbContext y el mismo tenant que el handler.
            opts.ServiceLocationPolicy = ServiceLocationPolicy.AlwaysAllowed;

            switch (role)
            {
                case MessagingRole.Worker:
                    opts.ListenToPostgresqlQueue(WorkerQueue);
                    opts.Schedules.ScheduleRecurring<DailyMaintenance>("0 3 * * *");
                    break;
                case MessagingRole.Migrations:
                    opts.Durability.Mode = DurabilityMode.ServerlessWithOutbox;
                    break;
                case MessagingRole.Api:
                default:
                    break;
            }

            ConfigureErrorPolicies(opts);
        });

        RegisterTenantAwareOutbox(builder.Services);

        return builder;
    }

    // Los mensajes que publica un caso de uso (incluidos los eventos de dominio) llevan el tenant de la sesión en
    // el envelope; el middleware del Worker lo restablece antes de cada handler (ver skill `multitenancy`).
    private static void RegisterTenantAwareOutbox(IServiceCollection services) =>
        services.AddScoped<IDbContextOutbox<AppDbContext>>(sp =>
        {
            var outbox = ActivatorUtilities.CreateInstance<DbContextOutbox<AppDbContext>>(sp);
            outbox.TenantId = sp.GetRequiredService<ITenantContext>().TenantId?.ToString();
            return outbox;
        });

    // Código generado de los handlers: en producción se carga el código pregenerado y versionado en
    // src/Core/Internal/Generated (arranque rápido, sin compilar en runtime); en desarrollo y tests se compila
    // en memoria con WolverineFx.RuntimeCompilation. Se regenera con:
    //   ConnectionStrings__appdb="Host=localhost" dotnet run --project src/Worker -- codegen write
    private static void ConfigureCodeGeneration(IHostApplicationBuilder builder)
    {
        string outputPath = Path.GetFullPath(
            Path.Combine(builder.Environment.ContentRootPath, "..", "Core", "Internal", "Generated"));

        builder.Services.CritterStackDefaults(defaults =>
        {
            defaults.GeneratedCodeOutputPath = outputPath;
            defaults.Development.GeneratedCodeMode = TypeLoadMode.Dynamic;
            defaults.Development.GeneratedCodeOutputPath = outputPath;

            defaults.Production.GeneratedCodeMode = TypeLoadMode.Static;
            defaults.Production.GeneratedCodeOutputPath = outputPath;
        });
    }

    // Errores transitorios de infraestructura: reintento corto, luego reintento programado y al final la cola de errores.
    private static void ConfigureErrorPolicies(WolverineOptions opts)
    {
        opts.OnException<NpgsqlException>(ex => ex.IsTransient)
            .RetryWithCooldown(100.Milliseconds(), 500.Milliseconds(), 1.Seconds())
            .Then.ScheduleRetry(30.Seconds(), 2.Minutes(), 10.Minutes())
            .Then.MoveToErrorQueue();

        opts.OnException<TimeoutException>()
            .RetryWithCooldown(100.Milliseconds(), 500.Milliseconds(), 1.Seconds())
            .Then.ScheduleRetry(30.Seconds(), 2.Minutes(), 10.Minutes())
            .Then.MoveToErrorQueue();
    }
}

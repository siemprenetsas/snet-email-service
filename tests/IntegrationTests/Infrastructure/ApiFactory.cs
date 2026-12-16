using Core.Infrastructure.Email;
using Core.Infrastructure.Messaging;
using Core.Infrastructure.Persistence;

using JasperFx.Resources;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

using Npgsql;

using Respawn;

using Testcontainers.PostgreSql;
using Testcontainers.Redis;

using Wolverine;
using Wolverine.Postgresql;

namespace IntegrationTests.Infrastructure;

// Api real contra PostgreSQL en Testcontainers (misma versión que el AppHost). Wolverine corre en modo solo y
// además escucha la cola `worker`, para que los tests vean el viaje completo Api → outbox → cola → handler.
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.6")
        .WithDatabase(PersistenceExtensions.DatabaseName)
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder("redis:8.10").Build();

    private Respawner? _respawner;

    // Reloj controlado por los tests. Solo avanza (FakeTimeProvider no permite retroceder).
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

    public string ConnectionString => _postgres.GetConnectionString();

    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "email-tests-storage-" + Guid.NewGuid().ToString("N"));

    public async ValueTask InitializeAsync()
    {
        // La cookie de sesión es siempre Secure: los clientes de prueba hablan HTTPS para que el CookieContainer
        // la reenvíe (TestServer simula el esquema).
        ClientOptions.BaseAddress = new Uri("https://localhost");

        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync());
        Environment.SetEnvironmentVariable("ConnectionStrings__redis", _redis.GetConnectionString());

        // La Api lee la cadena al construirse (Program.cs), antes de que apliquen los overrides del factory.
        Environment.SetEnvironmentVariable($"ConnectionStrings__{PersistenceExtensions.DatabaseName}", ConnectionString);

        // Límite alto: los tests inician muchas sesiones desde la misma IP. El test de rate limiting usa un host
        // derivado con un límite bajo.
        Environment.SetEnvironmentVariable("RateLimiting__Auth__PermitLimit", "100000");

        // Almacenamiento local en una carpeta temporal propia de esta ejecución; el CDN se simula en /media.
        Environment.SetEnvironmentVariable("Storage__Local__RootPath", StorageRoot);
        Environment.SetEnvironmentVariable("Storage__Public__BaseUrl", "https://localhost/media");

        await using (var db = CreateDbContext())
        {
            await db.Database.MigrateAsync();
        }

        // Arranca el host (provisiona Wolverine) y ejecuta las tareas del MigrationService (planes, particiones).
        await using (var scope = Services.CreateAsyncScope())
        {
            foreach (IDatabaseInitializer initializer in scope.ServiceProvider.GetServices<IDatabaseInitializer>())
            {
                await initializer.InitializeAsync(CancellationToken.None);
            }
        }

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["public"],

            // Datos de referencia sembrados una vez (planes) y claves de Data Protection en memoria del host.
            TablesToIgnore = ["__EFMigrationsHistory", "plans", "data_protection_keys"],
        });
    }

    // Correos que el Worker (escuchando en este host) habría enviado.
    public FakeEmailSender Emails { get; } = new();

    public async Task ResetStateAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner!.ResetAsync(connection);
        await _redis.ExecAsync(["redis-cli", "FLUSHDB"]);
        Emails.Clear();
    }

    // Contexto nuevo e independiente de la petición, para verificar efectos en la base. Con `tenantId` aplica el
    // filtro de ese tenant; sin él, las entidades de tenant solo se ven con IgnoreQueryFilters.
    public AppDbContext CreateDbContext(Guid? tenantId = null) =>
        new(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(ConnectionString)
                .UseSnakeCaseNamingConvention()
                .Options,
            new FixedTenantContext(tenantId));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _redis.DisposeAsync();
        await _postgres.DisposeAsync();
        if (Directory.Exists(StorageRoot))
        {
            Directory.Delete(StorageRoot, recursive: true);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            // El host de tests también procesa la cola del Worker: los correos se capturan en memoria.
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);

            // En producción lo provisiona el MigrationService; aquí lo hace el propio host al arrancar.
            services.AddResourceSetupOnStartup();
            services.RunWolverineInSoloMode();
            services.ConfigureWolverine(opts => opts.ListenToPostgresqlQueue(MessagingExtensions.WorkerQueue));
        });
    }
}
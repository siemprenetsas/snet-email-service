using Aspire.Hosting.Docker.Resources.ComposeNodes;
using Aspire.Hosting.Docker.Resources.ServiceNodes;

using Volume = Aspire.Hosting.Docker.Resources.ServiceNodes.Volume;

var builder = DistributedApplication.CreateBuilder(args);

// Destino de `aspire publish` / `aspire deploy`: genera el docker-compose.yaml que se despliega en local
// (Docker Desktop, `aspire deploy --environment local`) y en Dokploy (ver skill `ci-cd-deploy`).
builder.AddDockerComposeEnvironment("compose")
    .WithDashboard(dashboard => dashboard.WithHostPort(18888))
    .ConfigureComposeFile(file => file.Volumes[ApiStorageVolume] = new Volume { Name = ApiStorageVolume, Driver = "local" });

// Infraestructura (ver skill `aspire-infra`). Versiones de imagen fijas: se actualizan a propósito, nunca solas.
var postgres = builder.AddPostgres("postgres")
    .WithImageTag("18.6")
    .WithDataVolume()
    .WithPgAdmin()
    .PublishAsDockerComposeService((_, service) =>
    {
        // Las migraciones esperan a que postgres acepte conexiones, no solo a que el contenedor inicie.
        service.Healthcheck = new Healthcheck
        {
            Test = ["CMD-SHELL", "pg_isready -U postgres"],
            Interval = "5s",
            Timeout = "5s",
            Retries = 12,
            StartPeriod = "10s",
        };
        service.Restart = "unless-stopped";
    });

var appDb = postgres.AddDatabase("appdb");

var redis = builder.AddRedis("redis")
    .WithImageTag("8.10")
    .WithDataVolume()
    .WithRedisInsight()
    .PublishAsDockerComposeService((_, service) => service.Restart = "unless-stopped");

// Servidor SMTP de desarrollo y del despliegue local: recibe los correos. En producción se usa Amazon SES.
// UI en http://localhost:8025 también en `aspire run` (los E2E leen los correos por su API).
var mailpit = builder.AddMailPit("mailpit")
    .WithHttpHostPort(8025)
    .WithExternalHttpEndpoints()
    .PublishAsDockerComposeService((_, service) =>
    {
        // Solo en la interfaz local del host: la UI de Mailpit no tiene autenticación y muestra todos
        // los correos capturados (enlaces de restablecimiento incluidos).
        service.Ports = ["127.0.0.1:${MAILPIT_HOST_PORT:-8025}:8025"];
        service.Restart = "unless-stopped";
    });

// URL pública de la SPA para los enlaces de los correos (invitaciones, restablecer contraseña). En `aspire run`
// la SPA la sirve Vite; en el compose, la Api.
var publicBaseUrl = builder.AddParameter(
    "public-base-url",
    builder.ExecutionContext.IsPublishMode ? "http://localhost:8180" : "http://localhost:5173",
    publishValueAsDefault: true);

// Intentos por minuto y por IP en login, setup, recuperación de contraseña e invitaciones. Los E2E (todas las
// pruebas desde la misma IP) lo suben con AUTH_RATE_LIMIT: `aspire deploy` no aplicó `Parameters__auth-rate-limit`
// sobre el valor por defecto (verificado en local y en CI).
var authRateLimit = builder.AddParameter(
    "auth-rate-limit",
    builder.Configuration["AUTH_RATE_LIMIT"] ?? "20",
    publishValueAsDefault: true);

// Aplica las migraciones y provisiona la mensajería; luego termina. Api y Worker esperan a que finalice.
var migrations = builder.AddDotnetProject("migrations", "../MigrationService/MigrationService.csproj")
    .WithReference(appDb)
    .WaitFor(appDb)
    .PublishAsDockerComposeService((_, service) =>
        service.DependsOn["postgres"] = new ServiceDependency { Condition = "service_healthy" });

var api = builder.AddDotnetProject("api", "../Api/Api.csproj", options => options.LaunchProfileName = "https")
    .WithEndpoint("https", endpoint => endpoint.Port = 7450)
    .WithReference(appDb)
    .WithReference(redis)
    .WithEnvironment("App__PublicBaseUrl", publicBaseUrl)
    .WithEnvironment("RateLimiting__Auth__PermitLimit", authRateLimit)
    .WaitFor(redis)
    .WaitForCompletion(migrations)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints()
    .PublishAsDockerComposeService((_, service) =>
    {
        // Puerto fijo en el host para el despliegue local (configurable con API_HOST_PORT).
        service.Ports = ["${API_HOST_PORT:-8180}:${API_PORT}", "127.0.0.1:8443:8443"];
        service.Environment["ASPNETCORE_FORWARDEDHEADERS_ENABLED"] = "false";
        service.Environment["ForwardedHeaders__KnownNetworks"] = "${FORWARDED_HEADERS_KNOWN_NETWORKS:-}";
        service.Environment["OAuth__Issuer"] = "${OAUTH_ISSUER:-https://localhost:8443}";
        service.Environment["OAuth__LocalCompose"] = "${OAUTH_LOCAL_COMPOSE:-true}";
        service.Environment["OAuth__SigningCertificate"] = "${OAUTH_SIGNING_CERTIFICATE:-}";
        service.Environment["OAuth__EncryptionCertificate"] = "${OAUTH_ENCRYPTION_CERTIFICATE:-}";
        service.Environment["OAuth__SigningPassword"] = "${OAUTH_SIGNING_PASSWORD:-}";
        service.Environment["OAuth__EncryptionPassword"] = "${OAUTH_ENCRYPTION_PASSWORD:-}";

        // Archivos (skill `file-storage`): disco en el compose local; S3 + CloudFront en producción con
        // STORAGE_PROVIDER=S3. El volumen se monta en el home del usuario no root de la imagen, que ya le pertenece:
        // Docker copia ese propietario al volumen vacío y la Api puede escribir.
        service.Environment["Storage__Provider"] = "${STORAGE_PROVIDER:-Local}";
        service.Environment["Storage__Local__RootPath"] = "/home/app/storage";
        service.Environment["Storage__Public__BaseUrl"] = "${STORAGE_PUBLIC_BASE_URL:-http://localhost:8180/media}";
        service.Environment["Storage__Public__Bucket"] = "${STORAGE_PUBLIC_BUCKET:-}";
        service.Environment["Storage__Private__Bucket"] = "${STORAGE_PRIVATE_BUCKET:-}";
        service.Environment["Storage__S3__Region"] = "${STORAGE_S3_REGION:-}";
        service.Environment["AWS_ACCESS_KEY_ID"] = "${AWS_ACCESS_KEY_ID:-}";
        service.Environment["AWS_SECRET_ACCESS_KEY"] = "${AWS_SECRET_ACCESS_KEY:-}";
        service.Volumes.Add(new Volume { Name = ApiStorageVolume, Type = "volume", Source = ApiStorageVolume, Target = "/home/app", ReadOnly = false });
        service.Restart = "unless-stopped";
    });

// En `aspire run` los archivos quedan en .storage/ (ignorado por git) y la SPA sirve /media por el proxy de Vite.
if (!builder.ExecutionContext.IsPublishMode)
{
    api.WithEnvironment("Storage__Local__RootPath", Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "..", ".storage")))
        .WithEnvironment("Storage__Public__BaseUrl", ReferenceExpression.Create($"{publicBaseUrl}/media"));
}

var worker = builder.AddDotnetProject("worker", "../Worker/Worker.csproj")
    .WithReference(appDb)
    .WithReference(redis)
    .WithReference(mailpit)
    .WithEnvironment("App__PublicBaseUrl", publicBaseUrl)
    .WaitFor(redis)
    .WaitForCompletion(migrations)
    .WithHttpHealthCheck("/health")
    .PublishAsDockerComposeService((_, service) => service.Restart = "unless-stopped");

// En `aspire run` la SPA queda en http://localhost:5173 (puerto fijo del proxy de Aspire): es la URL
// por defecto de Playwright (`npm run test:e2e`). Vite escucha detrás en un puerto dinámico.
var web = builder.AddViteApp("web", "../Web")
    .WithEndpoint("http", endpoint => endpoint.Port = 5173)
    .WithReference(api)
    .WaitFor(api);

// Al publicar, el build de Vite se copia al wwwroot de la Api: la Api sirve la SPA.
api.PublishWithContainerFiles(web, "wwwroot");

// Imágenes para el despliegue remoto. Solo en CI (release.yml), que define REGISTRY_ENDPOINT y
// REGISTRY_REPOSITORY: sin ellos no hay registro y el despliegue local nunca sube imágenes.
var registryEndpoint = builder.Configuration["REGISTRY_ENDPOINT"];
var registryRepository = builder.Configuration["REGISTRY_REPOSITORY"];
if (!string.IsNullOrWhiteSpace(registryEndpoint) && !string.IsNullOrWhiteSpace(registryRepository))
{
    var registry = builder.AddContainerRegistry("ghcr", registryEndpoint, registryRepository);
    migrations.WithContainerRegistry(registry);
    api.WithContainerRegistry(registry);
    worker.WithContainerRegistry(registry);
}

// Tag inmutable de las imágenes (sha-<commit>) para que cada despliegue apunte a una versión exacta.
var appVersion = builder.Configuration["APP_VERSION"];
if (!string.IsNullOrWhiteSpace(appVersion))
{
    migrations.WithRemoteImageTag(appVersion);
    api.WithRemoteImageTag(appVersion);
    worker.WithRemoteImageTag(appVersion);
}

builder.Build().Run();

partial class Program
{
    // Volumen del compose con los archivos de la Api (proveedor Local).
    private const string ApiStorageVolume = "api-storage";
}

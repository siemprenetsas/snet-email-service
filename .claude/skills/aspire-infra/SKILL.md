---
name: aspire-infra
description: Orquestación local con .NET Aspire (AppHost: postgres, redis, mailpit, migrations, api, worker, web) e integraciones cliente. Úsala al agregar un recurso de infraestructura o un servicio al entorno de desarrollo.
---

# Infraestructura con Aspire

## Cuándo usarla
- Agregar o cambiar un recurso (base de datos, caché, contenedor auxiliar).
- Agregar un proyecto nuevo al AppHost o cambiar dependencias de arranque.

## OAuth local

Ejecuta `npm run build` en `src/Web` antes de iniciar Aspire para probar la SPA de consentimiento en el origen de la API, `https://localhost:7450`. El compose local expone `https://localhost:8443` en loopback con un certificado autofirmado.

## Reglas
1. Todo recurso de desarrollo se declara en `src/AppHost/AppHost.cs`. Nombres fijos: `postgres`, `appdb`, `redis`, `mailpit`, `migrations`, `api`, `worker`, `web`.
2. Contenedores con datos usan `WithDataVolume()` y versión de imagen fija (`WithImageTag`: postgres `18.6`, redis `8.10`). Los tests de integración usan la misma imagen de postgres.
3. Herramientas de inspección solo en desarrollo: `WithPgAdmin()`, `WithRedisInsight()`.
4. Los servicios reciben conexiones con `WithReference(...)` y esperan con `WaitFor(...)`. Api y Worker esperan las migraciones con `WaitForCompletion(migrations)`.
5. Los proyectos consumen recursos con las **integraciones cliente** de Aspire (`AddNpgsqlDbContext`, `AddRedisClient`...) usando el mismo nombre del recurso.
6. Todos los hosts llaman `builder.AddServiceDefaults()` (OpenTelemetry, health checks, resiliencia) y `app.MapDefaultEndpoints()` si son web.
7. Servicios de nube sin emulador libre se sustituyen localmente: SMTP → Mailpit, S3 → disco local, SQS → colas de PostgreSQL. La selección se hace por configuración, no con `if (IsDevelopment)` en negocio.
8. Parámetros secretos con `builder.AddParameter("name", secret: true)`.
9. El AppHost también genera el despliegue (`aspire publish`/`aspire deploy` con Docker Compose, skill `ci-cd-deploy`); mantenlo coherente con producción. Los ajustes del compose van en `PublishAsDockerComposeService`: health check de postgres, `depends_on` con `service_healthy`, puertos fijos del host con valor por defecto (`${API_HOST_PORT:-8180}`) y `restart: unless-stopped`.
10. El registro de contenedores (`AddContainerRegistry` + `WithContainerRegistry`) y el tag remoto (`WithRemoteImageTag`) se agregan solo si existen `REGISTRY_ENDPOINT`/`REGISTRY_REPOSITORY` y `APP_VERSION` (CI). Así el despliegue local nunca sube imágenes. Son APIs en evaluación (`ASPIRECOMPUTE003`, `ASPIREPIPELINES003`), suprimidas con justificación solo para `src/AppHost/**`.

## Ejemplo
```csharp
var postgres = builder.AddPostgres("postgres").WithImageTag("18.6").WithDataVolume().WithPgAdmin();
var appdb = postgres.AddDatabase("appdb");
var redis = builder.AddRedis("redis").WithImageTag("8.10").WithDataVolume().WithRedisInsight();

var migrations = builder.AddDotnetProject("migrations", "../MigrationService/MigrationService.csproj")
    .WithReference(appdb).WaitFor(appdb);

var api = builder.AddDotnetProject("api", "../Api/Api.csproj")
    .WithReference(appdb).WithReference(redis)
    .WaitForCompletion(migrations).WaitFor(redis)
    .WithHttpHealthCheck("/health").WithExternalHttpEndpoints();

builder.AddDotnetProject("worker", "../Worker/Worker.csproj")
    .WithReference(appdb).WithReference(redis)
    .WaitForCompletion(migrations);
```

## Prohibido
- Cadenas de conexión hardcodeadas en appsettings para recursos de Aspire.
- `docker run` manual o compose paralelo para desarrollo.
- Imágenes con tag `latest`.
- Lógica de negocio dependiente del entorno.

## Verificación
- `aspire run` levanta todos los recursos en estado saludable.

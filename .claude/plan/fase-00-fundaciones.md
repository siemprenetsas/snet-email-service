# Plan F0 · Fundaciones técnicas

> Al aprobarse, este contenido se guarda como `.claude/plan/fase-00-fundaciones.md` (convención del plan maestro). La implementación empieza solo con tu "autorizado".

## Context

El plan maestro (`.claude/plan/00-plan-maestro.md`) define F0 como el esqueleto ejecutable sobre el que cada fase solo agrega slices. Hoy el repo tiene:
- el scaffold de los hosts (Api, Worker, MigrationService, AppHost con postgres/redis/mailpit/web);
- los paquetes en CPM;
- `AppDbContext` vacío;
- un test de arquitectura de hosts;
- la base del frontend (shadcn, router, Query, el mutator `http.ts`, MSW, Playwright).

Todavía no hay:
- kernel: `Result`, `Entity`, `IModule`;
- Wolverine, ProblemDetails/`ToHttpResult`, `WithValidation`;
- fixture de integración, layout de la app y CI/CD.

**Resultado esperado:** un módulo temporal `Samples` recorre todo el flujo (UI → API → outbox → Worker → BD → UI), con tests en todas las capas. CI en verde en GitHub, imágenes en GHCR y un despliegue inicial en Docker Desktop con el mismo docker-compose que genera Aspire. Staging en Dokploy queda preparado pero diferido hasta que el VPS esté disponible.

## Decisiones tomadas en esta sesión

| Tema | Decisión |
|---|---|
| Slice de validación | Módulo temporal **Samples** (entidad `Note`). Endpoints `AllowAnonymous` activos solo con `Samples:Enabled=true` (dev, CI, staging). Se elimina al cerrar F1, con una migración que borra la tabla. |
| Outbox en casos de uso | El handler (clase `AddScoped` invocada desde el endpoint) guarda con `IDbContextOutbox<AppDbContext>.SaveChangesAndFlushMessagesAsync(ct)`. Así Wolverine extrae los eventos de dominio del ChangeTracker (verificado en la documentación de Wolverine). Se actualizan las skills. |
| Imágenes y despliegue | `aspire do push` (imágenes a GHCR vía `AddContainerRegistry`) + `aspire publish` (docker-compose) → Dokploy despliega el compose. No hay Dockerfiles propios. |
| Repositorio | Remoto `https://github.com/siemprenetsas/snet-email-service.git`. Se trabaja en `dev` y entra a `main` por PR. |
| Despliegue inicial | **El VPS aún no está disponible.** El primer despliegue es en **Docker Desktop**, con el mismo docker-compose que genera Aspire para Dokploy: `aspire deploy --environment local` genera el compose y el `.env.local` en `aspire-output/`, construye las imágenes en local y ejecuta `docker compose up -d`. `aspire destroy --environment local` lo baja. Ver B5b. |
| Staging | Diferido hasta tener el VPS. `release.yml` publica las imágenes en GHCR y el compose como artefacto; el webhook de Dokploy se dispara solo si existe el secret. No bloquea el cierre de F0. |

## Orden de construcción

Cada bloque compila y tiene sus tests en verde antes de pasar al siguiente. Los commits se hacen por bloque en `dev`, solo con tu autorización.

### B0 · Repositorio
- `git remote add origin https://github.com/siemprenetsas/snet-email-service.git`; empujar `main` y `dev`.
- Confirmar que `.vs/`, `src/Web/dist/` y `aspire-output/` están ignorados (ya lo están en `.gitignore`).

### B1 · Kernel (`src/Core/Shared/`)
- **Resultados y errores:**
  - `Error(string Code, string Description, ErrorType Type)` y `ErrorType`: Validation, NotFound, Conflict, Forbidden, Unauthorized, Failure.
  - `Result` y `Result<T>`, con conversión implícita desde `Error` y desde `T`.
- **Entidades y eventos:**
  - `Entity`: `Id` (Guid v7), `DomainEvents`, `Raise()`, `ClearDomainEvents()`.
  - Interfaces marcadoras `IDomainEvent` e `IIntegrationEvent`.
  - `IAuditable`: `CreatedAt`, `CreatedBy?`, `UpdatedAt?`, `UpdatedBy?`. En F0, `CreatedBy`/`UpdatedBy` quedan en null; F1 los llena desde `ITenantContext`.
- **Módulos:** `IModule` (`AddServices(IServiceCollection, IConfiguration)`, `MapEndpoints(IEndpointRouteBuilder)`) y extensiones `AddModules(params IModule[])` / `MapModules()` para registrarlos explícitamente.
- **Paginación:** `CursorPage<T>` (keyset por Id v7) y `PagedList<T>` (offset), cada uno con su request de página.
- **HTTP** (`Shared/Http/`):
  - `ToHttpResult(...)`: `ErrorType` → ProblemDetails con extensiones `code` y `traceId`.
  - Filtro `WithValidation<T>()` → 400 `ValidationProblem` con claves en camelCase.
- **Validación:** `AddValidatorsFromAssembly(..., includeInternalTypes: true)`.

### B2 · Persistencia (`src/Core/Infrastructure/Persistence/`)
- **`AppDbContext`:**
  - `modelBuilder.MapWolverineEnvelopeStorage()`, excluyendo esas tablas de las migraciones de EF. Wolverine provisiona su propio esquema.
  - Convención global: `xmin` como row version para toda entidad que herede de `Entity`.
  - Enums guardados como string.
- **`AuditableInterceptor`:** llena las fechas de `IAuditable` con `TimeProvider` (UTC).
- **Concurrencia:** `DbUpdateConcurrencyException` → 409 ProblemDetails con un `IExceptionHandler`. Las excepciones inesperadas → 500 sin stack trace.
- `TimeProvider.System` registrado en `AddPersistence`.
- **Migraciones:** `InitialCreate` (vacía, como base) y `AddSamplesNotes`.
- **MigrationService:** además de `MigrateAsync`, provisiona el almacenamiento de Wolverine. Api y Worker no autoprovisionan en producción. La API exacta (`AutoBuildMessageStorageOnStartup` / admin del message store) se verifica en la documentación al implementar.

### B3 · Mensajería (`src/Core/Infrastructure/Messaging/`)
- `AddMessaging(builder, MessagingRole.Api | Worker)` configura:
  - `UsePostgresqlPersistenceAndTransport(appdb, "wolverine", transportSchema: "queues")`;
  - `UseEntityFrameworkCoreTransactions()`, `Policies.AutoApplyTransactions()`, `Policies.UseDurableLocalQueues()`;
  - `PublishDomainEventsFromEntityFrameworkCore<Entity>(e => e.DomainEvents)`;
  - descubrimiento de handlers en el assembly de Core.
- **Ruteo:** la Api publica los eventos y mensajes a la cola PostgreSQL `worker` y no escucha colas. El Worker escucha `worker` (`ListenToPostgresqlQueue`).
- **Política base de errores:** `NpgsqlException` transitoria y `TimeoutException` → `RetryWithCooldown` → `ScheduleRetry` → cola de errores.
- La propagación de `TenantId` en el envelope queda para F1 (Wolverine soporta el parámetro `TenantId` en los handlers).

### B4 · Hosts
- **Api `Program.cs`** (solo composición):
  - `AddServiceDefaults`, `AddPersistence`, `AddMessaging(Api)`, `AddModules(new SamplesModule())`;
  - ProblemDetails personalizado y el `IExceptionHandler`;
  - JSON en camelCase con `JsonStringEnumConverter`;
  - OpenAPI (sigue generándose en build hacia `src/Web/openapi`) y Scalar solo en desarrollo;
  - `MapModules()`; se mantiene el fallback 404 de `/api` y el de la SPA.
- **Worker:** `AddServiceDefaults`, `AddPersistence`, `AddMessaging(Worker)`, `AddModules(...)` (solo servicios).
- **ServiceDefaults:** `/health` y `/alive` también fuera de desarrollo, sin detalle en la respuesta. Los necesitan los health checks del compose.

### B5 · AppHost
- Tags de imagen fijos: postgres 17 y redis con versión fija (se verifica la vigente).
- Parámetro `Samples:Enabled` hacia la Api.
- `AddContainerRegistry("ghcr", registry-endpoint, registry-repository)` con `WithContainerRegistry` en api, worker y migrations. **Se registra solo si los parámetros del registro tienen valor** (CI), para que el despliegue local nunca empuje imágenes a GHCR. Al implementar se verifica si `aspire deploy` incluye el paso de push cuando hay un registro configurado.
- `WithRemoteImageTag` tomado de `APP_VERSION` (`sha-<commit>`), para que el despliegue use tags inmutables.
- Los avisos de APIs experimentales (`ASPIRECOMPUTE003`, `ASPIREPIPELINES003`) se suprimen en `.editorconfig` solo para `src/AppHost/**`, con la justificación escrita.
- Revisar que `aspire publish` produzca el compose con:
  - `migrations` → `service_completed_successfully` antes de api y worker;
  - la SPA en el `wwwroot` de api (ya está `PublishWithContainerFiles`).

### B5b · Despliegue local en Docker Desktop
Prueba en local el mismo artefacto que usará Dokploy, sin Dockerfiles propios. Las imágenes del backend salen del SDK de .NET (`PublishContainer`); la de la SPA, del build de Vite que hace Aspire.
- **Comando:** `aspire deploy --environment local`:
  - genera `aspire-output/docker-compose.yaml` y `.env.local` con valores, incluida la contraseña de postgres generada;
  - construye las imágenes en local y ejecuta `docker compose up -d --remove-orphans`.
  
  `aspire-output/` ya está en `.gitignore`, así que los secretos no se versionan. Si `aspire deploy` intentara empujar imágenes, la alternativa es `aspire do prepare-compose --environment local` seguido de `docker compose --env-file .env.local up -d`, sobre los mismos archivos.
- **Configuración del entorno `local`:**
  - los servicios corren con `ASPNETCORE_ENVIRONMENT=Production`, igual que en el VPS (sin Scalar ni páginas de desarrollo);
  - parámetros por entorno: `Samples:Enabled=true`;
  - Mailpit dentro del compose como servidor SMTP;
  - solo se exponen en el host la api (SPA incluida) y la UI de Mailpit. Postgres y Redis quedan en la red interna del compose.
- **Health checks del compose:**
  - `migrations` termina antes de que arranquen api y worker (`service_completed_successfully`);
  - api y worker exponen `/health` (ver B4).
- **Pruebas sobre el despliegue:**
  - `curl http://localhost:<puerto>/health`;
  - en la SPA, crear una nota → "Procesada";
  - `npm run test:e2e` con `E2E_BASE_URL` apuntando al compose: `playwright.config.ts` acepta la URL base por variable de entorno, con Aspire como valor por defecto;
  - `docker compose logs` sin errores; los reinicios conservan los datos en el volumen de postgres.
- **Bajar:** `aspire destroy --environment local` (borra contenedores, red y volúmenes; pide confirmación).
- **Documentación:**
  - sección "Despliegue local" en `CLAUDE.md` (comandos) y en la skill `ci-cd-deploy`;
  - se deja escrito que es el mismo compose que desplegará Dokploy.

### B6 · Módulo temporal `Samples` (vía `feature-workflow` + `slice-compliance`)
- **Ubicación:** `src/Core/Modules/Samples/`.
- **Entidad:**
  - `Note : Entity, IAuditable` con `Title` (`TitleMaxLength` = 200) y `ProcessedAt?`;
  - `Create()` levanta `NoteCreatedDomainEvent`;
  - `MarkProcessed(now)` devuelve `Result`;
  - `NoteErrors`.
- **Persistencia:** `NoteConfiguration`.
- **Slices:**
  - `CreateNote` (POST, Validator, outbox);
  - `GetNote` (GET `{id:guid}`, proyección);
  - `ListNotes` (GET con `CursorPage`).
- **Evento en el Worker:** `NoteCreatedDomainEventHandler` marca `ProcessedAt`. Demuestra el viaje Api → cola → Worker.
- **Registro:** `SamplesModule` + `SamplesOptions` (`Enabled`, validado al arrancar). Si está deshabilitado, no mapea endpoints.
- **Ítems N/A en `slice-compliance`:** permisos, multi-tenant, auditoría y MCP, porque llegan en F1 y F2. Se documenta en el reporte.

### B7 · Tests backend
- **UnitTests:**
  - `Result`/`Error`, `Entity.Raise`, `Note` (éxito y cada error) y el `Validator` de `CreateNote`;
  - `FakeTimeProvider`: agregar `Microsoft.Extensions.TimeProvider.Testing` a `Directory.Packages.props`.
- **IntegrationTests:**
  - `PostgresFixture` (`[assembly: AssemblyFixture]`, `postgres:17`, migraciones + almacenamiento de Wolverine).
  - `ApiFactory : WebApplicationFactory<Program>`: conexión al contenedor, Wolverine en modo local/solo y transportes externos deshabilitados.
  - Base `IntegrationTest` con Respawn, que excluye `__EFMigrationsHistory` y los esquemas de Wolverine.
  - Casos:
    - Notes: 201, 400 con el campo `title`, 404 por id inexistente, paginación por cursor, 409 por concurrencia;
    - forma del ProblemDetails (`code`, `traceId`);
    - tracked session: `CreateNote` → el evento procesado deja `ProcessedAt`;
    - `/api/x` desconocido → 404.
  - **Convención:** todo endpoint tiene metadata de autorización o `AllowAnonymous` (inspecciona `EndpointDataSource`). Va aquí y no en ArchitectureTests porque necesita el host levantado.
- **ArchitectureTests** (amplía `tests/ArchitectureTests/HostDependencyTests.cs`):
  - aislamiento entre módulos (`Contracts` sí, el resto no), descubriendo los módulos por namespace;
  - `Core.Shared` no depende de `Modules` ni de `Infrastructure`;
  - los hosts no dependen de `AppDbContext` ni de entidades;
  - entidades, handlers, validadores y configuraciones son `internal`.

### B8 · Frontend (`src/Web`)
- **Shell:**
  - layout `_app` con el `sidebar` de shadcn (se agrega con la CLI), header con alternancia de tema (`next-themes`) y navegación declarativa;
  - `_auth` vacío preparado para F1;
  - `RouterContext` queda listo para recibir `auth` en F1.
- **Errores:**
  - `notFoundComponent` (404), ruta `/forbidden` (403);
  - `errorComponent` por defecto con "Reintentar" y `pendingComponent` con Skeleton.
- **Módulo `src/modules/samples/`:**
  - tabla de notas con paginación por cursor en los search params;
  - formulario `NoteForm` (TanStack Form + Zod generado, 400 → campos con `toFieldErrors`);
  - estado "Procesada" que se actualiza al refrescar la consulta;
  - rutas delgadas `_app/samples/notes/index.tsx` y `new.tsx`.
- **Cliente:** `npm run api:generate` después de `dotnet build`.
- **Tests:**
  - Vitest + MSW (mocks de Orval) para `NoteForm` (éxito, 400 mapeado, 500) y la tabla (vacío, error);
  - E2E `e2e/samples-notes.spec.ts`: crear una nota y verla "Procesada";
  - E2E `e2e/shell.spec.ts`: 404 y alternancia de tema.
- Se reemplaza la página de bienvenida del scaffold (`src/routes/index.tsx`) por un inicio dentro de `_app`.

### B9 · CI/CD (`.github/workflows/`)
- **`ci.yml`** (PR y push a `main`/`dev`), con jobs en paralelo:
  - **backend:** `setup-dotnet` con `global.json` → `dotnet build -c Release` → `git diff --exit-code src/Web/openapi` → `dotnet test --solution Email.slnx` (Testcontainers con el Docker del runner);
  - **frontend:** `npm ci` → `api:generate` + `git diff --exit-code src/api/generated` → typecheck → lint → format:check → test → build;
  - **security:** `dotnet list package --vulnerable --include-transitive` (falla si hay resultados) y `npm audit --audit-level=high`;
  - **e2e** (solo `main`): Aspire CLI → `aspire run` en segundo plano → esperar `/health` → `npm run test:e2e`; trace y screenshots solo si falla.
- **`codeql.yml`:** `csharp` y `javascript-typescript`.
- **`release.yml`** (push a `main`):
  - login a GHCR con `GITHUB_TOKEN` (`packages: write`);
  - `aspire do push` con `Parameters__registry_endpoint=ghcr.io`, `Parameters__registry_repository=siemprenetsas/snet-email-service` y `APP_VERSION=sha-<commit>`;
  - `aspire publish` → artefacto del compose;
  - webhook de Dokploy (`DOKPLOY_WEBHOOK_URL`) solo si el secret existe. Hoy no existe porque no hay VPS, así que el paso se omite.
- Acciones fijadas por versión mayor y `permissions` mínimos en cada workflow.

### B10 · Documentación y skills
Se actualizan las skills y documentos que cambian con las decisiones de esta sesión:

| Archivo | Cambio |
|---|---|
| `use-cases`, `auditing`, `domain-events` | Guardar con `IDbContextOutbox` |
| `persistence` | `xmin` por convención global; tablas de Wolverine fuera de las migraciones |
| `ci-cd-deploy` | `aspire do push`/`aspire publish` en vez de Dockerfiles; despliegue local con `aspire deploy --environment local` |
| `aspire-infra` | Registro de contenedores (condicional), tags de imagen, entorno `local` |
| `e2e-tests` | `E2E_BASE_URL` para correr contra el compose |
| `backend-integration-tests` | Wolverine en tests |
| `CLAUDE.md` | Comandos de publicación y de despliegue local |
| Plan maestro | F0 dice "Dockerfiles" → compose de Aspire |

## Archivos críticos

| Archivo | Acción |
|---|---|
| `src/Core/Shared/**` | Nuevo (kernel) |
| `src/Core/Infrastructure/Persistence/AppDbContext.cs`, `PersistenceExtensions.cs` | Modificar |
| `src/Core/Infrastructure/Messaging/MessagingExtensions.cs` | Nuevo |
| `src/Core/Modules/Samples/**` | Nuevo (temporal) |
| `src/Api/Program.cs`, `src/Worker/Program.cs`, `src/MigrationService/MigrationWorker.cs` | Modificar |
| `src/ServiceDefaults/Extensions.cs` | `/health` y `/alive` en todos los entornos |
| `src/AppHost/AppHost.cs`, `.editorconfig` | Registro, tags, supresiones justificadas |
| `Directory.Packages.props` | + `Microsoft.Extensions.TimeProvider.Testing` (+ `Testcontainers` si hace falta) |
| `tests/**` | Fixture, tests unitarios, de integración y de arquitectura |
| `src/Web/src/routes/**`, `src/Web/src/modules/samples/**`, `src/Web/e2e/**` | Shell, errores y Samples |
| `.github/workflows/ci.yml`, `codeql.yml`, `release.yml` | Nuevos |
| `src/Web/playwright.config.ts` | `E2E_BASE_URL` opcional, para correr contra el compose de Docker Desktop |

**Se reutiliza:** `AddPersistence` con `AddNpgsqlDbContext` + snake_case, `MigrationWorker`, `HostDependencyTests`, `src/Web/src/api/http.ts` (`customFetch`, `ApiError`, `toFieldErrors`), `src/Web/src/lib/query-client.ts`, `src/Web/src/lib/format.ts`, `src/Web/src/test/{render,server,setup}`, los componentes de `src/Web/src/components/ui/*`, `orval.config.ts` y `playwright.config.ts`.

## Verificación (definición de terminado de F0)

1. **Backend:**
   - `dotnet build` con 0 warnings;
   - `dotnet test --solution Email.slnx` en verde (unitarios, integración con Testcontainers y arquitectura).
2. **Frontend** (en `src/Web`):
   - `npm run api:generate && git diff --exit-code src/api/generated`;
   - `npm run typecheck && npm run lint && npm run format:check && npm test`.
3. **Entorno local:**
   - `aspire run` → todos los recursos saludables;
   - en la SPA, crear una nota → aparece "Procesada" (prueba el viaje Worker/outbox);
   - la nota se ve en pgAdmin;
   - Scalar en `/scalar`.
4. **E2E:** `npm run test:e2e` contra Aspire.
5. **Docker Desktop:**
   - `aspire deploy --environment local` deja todos los servicios saludables;
   - `/health` responde;
   - en la SPA, una nota llega a "Procesada";
   - `npm run test:e2e` con `E2E_BASE_URL` en verde;
   - `aspire destroy --environment local` limpia todo.
6. **`slice-compliance`** del módulo Samples sin ❌ (con los N/A justificados) + `security-audit` en modo feature.
7. **GitHub:**
   - PR `dev` → `main` con CI y CodeQL en verde;
   - el release publica las imágenes `sha-<commit>` en GHCR y el artefacto del compose.
   
   El despliegue a staging en Dokploy queda fuera de F0 hasta que exista el VPS.

## Riesgos y puntos abiertos

| # | Punto | Mitigación |
|---|---|---|
| 1 | **VPS con Dokploy aún no disponible** (confirmado) | Despliegue inicial en Docker Desktop con el mismo compose (B5b). Staging se activa después: secret `DOKPLOY_WEBHOOK_URL` y el compose del release, sin cambiar código. |
| 1b | `aspire deploy` podría empujar a GHCR si hay un registro configurado | El registro solo se agrega con parámetros presentes (CI). Alternativa: `prepare-compose` + `docker compose up`. |
| 1c | Docker Desktop en Windows: contenedores Linux, recursos y puertos ocupados | Requisito: modo Linux containers. Puertos del host configurables por parámetro del entorno `local`. |
| 2 | Tablas de Wolverine dentro del modelo de EF (`MapWolverineEnvelopeStorage`) | Excluirlas de las migraciones y verificar con una migración de prueba que no aparezcan |
| 3 | APIs experimentales de Aspire (registro, tags remotos) | Suprimir los avisos solo en AppHost, con justificación; revisar al actualizar Aspire |
| 4 | E2E con `aspire run` en GitHub Actions (tiempo y Docker) | Job solo en `main`; si resulta inestable, se separa como workflow manual |
| 5 | La entidad temporal `Samples` deja una migración que hay que revertir | Tarea explícita al cerrar F1: borrar el módulo + migración `RemoveSamples` |

## Desviaciones durante la implementación

Decisiones y hallazgos que cambiaron el plan, con su motivo:

| Tema | Plan | Implementado | Motivo |
|---|---|---|---|
| Código generado de Wolverine | No previsto | `TypeLoadMode.Static` en producción (código en `src/Core/Internal/Generated`, verificado en CI) y `Dynamic` en desarrollo | Wolverine 7 exige código pregenerado en Production. Decidido contigo en la entrevista |
| Handlers y eventos de Wolverine | `internal` (skills) | `public`; los `Handler` de casos de uso llevan `[WolverineIgnore]` | Wolverine solo descubre tipos públicos (analizador WOLV0001). Excepción documentada en los tests de arquitectura |
| Nombre del handler de un evento | `NoteCreatedDomainEventHandler` | `NoteCreatedHandler` | CA1711 prohíbe el sufijo `EventHandler` |
| MigrationService | `MigrationWorker` en el host | `DatabaseMigrator` en Core; migra y luego provisiona Wolverine, antes de que arranque su runtime | En Docker la base no existe en el primer arranque y Wolverine valida su almacenamiento al iniciar; además el host no debe depender de `AppDbContext` |
| Postgres | 17 | 18.6 (versión fija vigente en Aspire 17) | Versión verificada al implementar |
| Puerto local de la Api | 8080 | 8180 (`API_HOST_PORT`) | El 8080 lo ocupa otro despliegue de Docker en tu máquina |
| Latencia de la cola | No previsto | LISTEN/NOTIFY de PostgreSQL | El sondeo tardaba hasta 5 s; con notificaciones, unos 180 ms |
| Migraciones | `InitialCreate` + `AddSamplesNotes` | Solo `AddSamplesNotes` | `InitialCreate` vacía no aporta; al cerrar F1, `RemoveSamples` la revierte |
| Layout `_auth` | Vacío en F0 | Se crea en F1 con el login | TanStack Router no admite un layout sin rutas hijas (choca con `/`) |
| E2E en CI | `aspire run` | `aspire deploy --environment ci` (compose) | Mismo artefacto que producción y puerto fijo |
| Tests de integración | Paralelos por clase | Secuenciales | Comparten la base y Respawn la limpia antes de cada test |
| Visibilidad del repositorio | Privado | Público, con escaneo de secretos, bloqueo de push con secretos y alertas de Dependabot | CodeQL en repositorios privados exige GitHub Code Security (solo organizaciones Team/Enterprise). Decidido contigo: opción C |
| Permisos de CodeQL | `contents: read`, `security-events: write` | + `actions: read` | El analizador consulta el run para subir los resultados |
| Mailpit en el compose | Puerto `8025` en todas las interfaces | `127.0.0.1:8025` | Hallazgo de `security-audit`: su UI no tiene autenticación y muestra los correos capturados |
| SPA en `aspire run` | Puerto dinámico | Puerto fijo `5173` (proxy de Aspire) | Es la URL por defecto de Playwright (`npm run test:e2e`) |

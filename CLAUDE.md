# Plataforma de envío de email (multi-tenant)

Plataforma SaaS de envío transaccional y masivo de email. Multi-tenant con BD compartida, con SuperAdmin de plataforma y roles por tenant, auditoría completa y servidor MCP para agentes de IA.

**Idioma:** código, tablas y rutas en inglés; comentarios, documentación, UI y skills en español.

## Flujo obligatorio para cualquier feature

1. `feature-workflow`: orden de construcción de punta a punta.
2. Las skills específicas de cada paso (ver índice).
3. `slice-compliance`: verificación del slice con un reporte ✅/❌ por ítem. Termina invocando `security-audit`.

Un feature no está terminado si `slice-compliance` tiene algún ❌.

## Stack

| Capa | Tecnología |
|---|---|
| Backend | .NET 11, ASP.NET Core Minimal APIs, EF Core 11 + PostgreSQL (Npgsql), Wolverine 7 (mensajería, outbox, colas), FluentValidation, Result pattern |
| Seguridad | ASP.NET Core Identity (cookies) + API keys + OpenIddict (OAuth 2.1 para MCP, CIMD propio) |
| MCP | ModelContextProtocol.AspNetCore 2.x (spec 2026-07-28, stateless): Tools, Resources, Prompts y extensión Tasks |
| Infraestructura | .NET Aspire (PostgreSQL, Redis, Mailpit), HybridCache + Redis, SignalR + backplane Redis, Amazon SES/SQS/S3 en producción |
| Frontend | React 19, Vite 8, TypeScript 7 estricto, TanStack Router/Query/Form/Table, Orval, Zod, shadcn/ui (Radix, preset Nova), Tailwind 4, Zustand |
| Tests | xUnit v3 (Microsoft.Testing.Platform), Shouldly, Testcontainers, Respawn, ArchUnitNET, Vitest, Testing Library, MSW 3, Playwright |
| Entrega | GitHub Actions → GHCR → Dokploy (VPS) |

## Integraciones (F2) y plantillas (F3)

Consulta [fase-02-integraciones.md](.claude/plan/fase-02-integraciones.md) para configurar OAuth, probar MCP y desplegar los certificados. La API pública expone solo endpoints marcados con `PublicIntegration`; esos endpoints aceptan también la cookie de la SPA, y el rate limit, la `Idempotency-Key` y la auditoría de uso aplican solo a las peticiones con `Bearer`. Operaciones de producto públicas: `GetIntegrationIdentity` (F2) y las de plantillas (F3: listar, obtener, crear, editar, vista previa y publicar), compartidas por REST y MCP. Los permisos que se pueden dar a integraciones están en `PermissionDelegation`. Las operaciones de prueba se registran únicamente en tests.

Consulta [fase-03-plantillas.md](.claude/plan/fase-03-plantillas.md) para el almacenamiento de imágenes (`Storage:*`, disco en desarrollo y S3 + CloudFront en producción) y sus límites (`Templates:Assets:*`).

## Estructura

```
src/
  AppHost/            Aspire: postgres(appdb), redis, mailpit, migrations, api, worker, web
  ServiceDefaults/    OpenTelemetry, health checks, resiliencia
  Core/               TODO el código de negocio
    Modules/<Module>/       un archivo por caso de uso; entidades del módulo; Contracts/ (público); Mcp/
    Shared/                 Result, Error, Entity, IModule, ITenantOwned, ITenantContext...
    Infrastructure/         Persistence, Email, Storage, Caching, Realtime, Auth, Mcp
  Api/                Host HTTP delgado (solo composición)
  Worker/             Host Wolverine delgado (colas, envíos, eventos SES)
  MigrationService/   Aplica migraciones y termina
  Web/                Frontend (src/modules espejo de los módulos del backend)
tests/
  UnitTests/  IntegrationTests/  ArchitectureTests/
```

## Reglas que no se negocian

- **Monolito modular.** Un módulo solo usa de otro lo que está en su `Contracts/`. Lo verifican los tests de arquitectura.
- **Sin lógica en los hosts.** Api y Worker solo componen.
- **Multi-tenant.** Toda entidad de tenant implementa `ITenantOwned`. Prohibido `IgnoreQueryFilters()` fuera de funciones de plataforma auditadas.
- **Autorización por permiso, nunca por rol.** Todo endpoint y toda tool MCP declaran `RequirePermission` (o `AllowAnonymous` explícito).
- **Result pattern.** `Result`/`Result<T>` tienen conversión implícita desde `Error` y desde `T`; se mapean a ProblemDetails con `ToHttpResult()`. Las excepciones son solo para lo inesperado.
- **Auditoría.** Los cambios de entidades los registra el interceptor; las acciones de negocio y de seguridad se registran explícitamente con `IAuditLog`.
- **Tiempo.** Usa `TimeProvider` y `DateTimeOffset` en UTC; nunca `DateTime.Now`.
- **Código generado.** `src/Web/src/api/generated/` (Orval), `src/Web/openapi/`, `src/Core/Internal/Generated/` (Wolverine) y las migraciones no se editan a mano. CI falla si están desactualizados.
- **Análisis estricto.** `TreatWarningsAsErrors` + `AnalysisLevel latest-recommended`. Nada se suprime sin justificación en `.editorconfig`.
- **Versiones de paquetes** solo en `Directory.Packages.props` (Central Package Management).

## Comandos

```bash
# Backend (raíz)
dotnet build                                 # 0 warnings; genera src/Web/openapi/Api.json
dotnet test --solution Email.slnx
dotnet ef migrations add <Name> --project src/Core --startup-project src/MigrationService --output-dir Infrastructure/Persistence/Migrations
aspire run                                   # levanta todo el entorno local
ConnectionStrings__appdb="Host=localhost" dotnet run --project src/Worker -- codegen write   # tras cambiar handlers de Wolverine
aspire deploy --environment local            # mismo docker-compose que Dokploy, en Docker Desktop (http://localhost:8180)
aspire destroy --environment local           # baja el despliegue local (borra volúmenes)

# Frontend (src/Web)
npm run api:generate                         # tras cambiar endpoints (después de dotnet build)
npm run typecheck && npm run lint && npm run format:check && npm test
npm run test:e2e                             # contra aspire run; o con E2E_BASE_URL=http://localhost:8180 contra el compose (ver skill e2e-tests: setup y límite de intentos)
# En Git Bash, corre Vitest desde PowerShell o con la unidad en mayúscula (C:\...): con "c:\" carga dos copias de vitest
```

## Índice de skills (`.claude/skills/`)

### Generales (reutilizables en otros proyectos)

| Área | Skills |
|---|---|
| Proceso | `feature-workflow` · `slice-compliance` · `security-audit` |
| Estructura y casos de uso | `module-structure` · `use-cases` · `endpoints` · `validation` · `domain-entities` · `domain-events` |
| Datos | `persistence` · `migrations` · `caching` · `file-storage` |
| Segundo plano | `background-messaging` · `realtime` |
| Seguridad y SaaS | `authentication` · `authorization` · `multitenancy` · `auditing` |
| IA | `mcp-server` |
| Infraestructura | `configuration` · `aspire-infra` · `ci-cd-deploy` |
| Tests backend | `backend-unit-tests` · `backend-integration-tests` · `architecture-tests` |
| Frontend | `ui-design` · `frontend-module` · `routing` · `data-fetching` · `forms` · `data-tables` · `client-state` · `frontend-tests` · `e2e-tests` |

### Funcionales (dominio email, prefijo `email-`)

| Skill | Cubre |
|---|---|
| `email-domain` | Glosario, módulos, entidades y estados oficiales. **Léela antes de cualquier feature funcional.** |
| `email-sending` | `IEmailSender` (SES y SMTP), rate limit, reintentos, idempotencia, List-Unsubscribe |
| `email-templates` | Liquid (Fluid) en sandbox, versionado, vista previa, editor |
| `email-campaigns` | Ciclo de vida, programación, lotes, progreso en vivo, estadísticas |
| `email-contacts` | Contactos, listas, segmentos, importación CSV, consentimiento |
| `email-deliverability` | Supresión, dominios de envío (DKIM/SPF/DMARC), umbrales de reputación |
| `email-ses-events` | SNS → SQS → Wolverine, correlación e idempotencia |
| `email-mcp-catalog` | Catálogo de tools, resources y prompts del producto, con permisos, scopes y confirmaciones |

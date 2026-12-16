# Plan maestro de implementación

> Documento rector. Cada fase tendrá su plan específico en `.claude/plan/fase-NN-<nombre>.md`, formulado en una sesión aparte a partir de este documento.
> Fuente de las decisiones: `CLAUDE.md` y las skills de `.claude/skills/`.

## 1. Objetivo y alcance

Construir una **plataforma SaaS multi-tenant de envío de email transaccional y masivo**. Debe incluir:

- Plantillas Liquid, contactos, campañas, dominios de envío propios y gestión de la entregabilidad.
- Una API pública con API keys y un servidor MCP para agentes de IA.
- Auditoría completa.
- Un SuperAdmin de plataforma con suplantación auditada.

### Fuera de alcance (decidido)

| Excluido | Motivo / alternativa |
|---|---|
| Facturación y cobros | Los planes solo definen límites; no hay pasarela de pago |
| Procesamiento de correo entrante | El dominio es envío, no recepción |
| Editor visual de arrastrar y soltar | Se usa editor de código + vista previa |
| Interfaz multi-idioma | Solo español |
| Extensiones MCP Apps y Skills; Sampling, Roots, Logging | Experimentales u obsoletas en la spec 2026-07-28 |
| DCR (registro dinámico OAuth) | Obsoleto; se implementa solo si un cliente MCP objetivo lo exige |
| LocalStack / MinIO | Sustitutos locales: Mailpit, disco y cola de PostgreSQL |

## 2. Arquitectura objetivo

```mermaid
flowchart LR
    subgraph Clientes
        SPA["SPA React<br/>(usuarios de tenant y SuperAdmin)"]
        EXT["Sistemas externos<br/>(API key)"]
        AI["Agentes de IA<br/>(MCP · OAuth 2.1 / API key)"]
    end

    subgraph Api["Api (host HTTP)"]
        REST["/api/v1<br/>Minimal APIs"]
        MCP["/mcp<br/>Tools · Resources · Prompts · Tasks"]
        OAUTH["/connect/*<br/>OpenIddict + CIMD"]
        HUB["/hubs/notifications<br/>SignalR"]
    end

    subgraph Worker["Worker (host Wolverine)"]
        HANDLERS["Handlers de mensajes<br/>envío · lotes · eventos · jobs"]
    end

    MIG["MigrationService<br/>(se ejecuta y termina)"]

    subgraph Core["Core (monolito modular)"]
        direction TB
        MODS["Modules: Tenants · Identity · Audit · SendingDomains<br/>Templates · Contacts · Suppressions · Sending · Campaigns"]
        SHARED["Shared: Result · Entity · IModule · ITenantContext · IAuditLog"]
        INFRA["Infrastructure: Persistence · Email · Storage<br/>Caching · Realtime · Auth · Mcp"]
    end

    subgraph Datos
        PG[("PostgreSQL<br/>datos · outbox/colas Wolverine<br/>tablas particionadas")]
        REDIS[("Redis<br/>HybridCache L2 · backplane SignalR<br/>rate limit · idempotencia")]
    end

    subgraph AWS["AWS (producción)"]
        SES["SES v2<br/>+ configuration sets"]
        SNS["SNS"]
        SQS["SQS"]
        S3[("S3")]
    end

    MAILPIT["Mailpit<br/>(solo desarrollo)"]

    SPA --> REST
    SPA <-.-> HUB
    EXT --> REST
    AI --> OAUTH
    AI --> MCP

    Api --> Core
    Worker --> Core
    MIG --> PG

    Core --> PG
    Core --> REDIS
    Core --> S3
    HANDLERS --> SES
    HANDLERS -. dev .-> MAILPIT
    SES --> SNS --> SQS --> HANDLERS
    HANDLERS -. progreso .-> REDIS -.-> HUB
```

**Principios** (detalle en las skills):

- Api y Worker son hosts delgados; toda la lógica vive en Core.
- Los módulos se comunican solo a través de `Contracts/` y eventos de integración.
- Hay un único `AppDbContext`, con outbox transaccional de Wolverine.
- El aislamiento por tenant es un filtro global de EF Core verificado con tests.
- La autorización es por permiso y aplica igual a HTTP y MCP: cada tool MCP reutiliza el handler de su caso de uso.

## 3. Fases

```mermaid
flowchart TD
    F0["F0 · Fundaciones técnicas"]
    F1["F1 · Plataforma SaaS<br/>tenants · identidad · permisos · auditoría núcleo"]
    F2["F2 · Integraciones<br/>API keys · API pública · MCP base · OAuth"]
    F3["F3 · Plantillas"]
    F4["F4 · Dominios de envío<br/>y envío transaccional"]
    F5["F5 · Eventos de entrega<br/>y entregabilidad"]
    F6["F6 · Contactos, listas<br/>y segmentos"]
    F7["F7 · Campañas y envío masivo"]
    F8["F8 · Analítica, reportes<br/>y visor de auditoría"]
    F9["F9 · Consola de plataforma<br/>(SuperAdmin)"]
    F10["F10 · Salida a producción"]

    F0 --> F1 --> F2
    F2 --> F3
    F2 --> F6
    F3 --> F4 --> F5
    F5 --> F7
    F6 --> F7
    F7 --> F8
    F2 --> F9
    F8 --> F10
    F9 --> F10

    classDef base fill:#e8eef9,stroke:#4a6fa5
    classDef func fill:#eaf6ec,stroke:#4a8f5a
    classDef ops fill:#fdf1e3,stroke:#c07a2c
    class F0,F1,F2 base
    class F3,F4,F5,F6,F7,F8 func
    class F9,F10 ops
```

**Paralelismo posible:** F3 ∥ F6 tras F2, y F9 en paralelo con F3–F8 a partir de F2.

### Definición de "terminado" (aplica a TODAS las fases)

- Cada caso de uso se construye con `feature-workflow` y pasa `slice-compliance` sin ❌, incluida `security-audit`.
- `dotnet build` sin warnings; `dotnet test`, typecheck, lint y `npm test` en verde en CI.
- Si la fase expone casos de uso al producto, agrega sus tools MCP según `email-mcp-catalog`.
- Hay tests E2E de Playwright para los flujos críticos de la fase.
- Se actualizan las skills que cambien (por ejemplo, `email-domain` si aparece un módulo nuevo).

---

### F0 · Fundaciones técnicas

**Objetivo:** dejar listo el esqueleto ejecutable para que cada feature posterior solo agregue slices.

| Área | Entregables |
|---|---|
| Kernel (Core.Shared) | `Result`/`Result<T>`/`Error`/`ErrorType`, `Entity` + eventos de dominio, `IModule` + registro explícito, `ToHttpResult()`, filtro `WithValidation<T>()`, `CursorPage<T>`/`PagedList<T>` |
| Persistencia | `AppDbContext` con convenciones (snake_case, `xmin`), interceptores base (auditable), `TimeProvider` |
| Mensajería | Wolverine en Api y Worker: persistencia PostgreSQL, outbox EF Core, publicación de eventos de dominio, política de reintentos base, colas locales durables |
| Api | ProblemDetails, OpenAPI + Scalar, grupo `/api/v1`, health checks |
| Tests | Fixture de integración (WebApplicationFactory + Testcontainers + Respawn), helpers de tracked sessions de Wolverine, reglas ArchUnitNET de módulos |
| Frontend | Layout de la app (shell, navegación, tema claro/oscuro), páginas de error (404/403), patrones base de `routing`, `data-fetching` y `forms` |
| CI/CD | GitHub Actions: build, tests (.NET y web), escaneo de vulnerabilidades, CodeQL. Imágenes a GHCR con `aspire do push` (sin Dockerfiles) y docker-compose generado por Aspire. Despliegue inicial en **Docker Desktop** con ese compose; staging en Dokploy cuando exista el VPS |
| Entorno | `aspire run` verificado de punta a punta |

**Salida:** un módulo de ejemplo interno (Samples) recorre todo el flujo; el compose de Aspire corre en Docker Desktop y el pipeline publica imágenes y compose listos para Dokploy.

---

### F1 · Plataforma SaaS: tenants, identidad, permisos y auditoría núcleo

**Objetivo:** usuarios autenticados que operan dentro de un tenant activo, con permisos y todo auditado.

| Área | Entregables |
|---|---|
| Tenants | Entidad Tenant con plan y límites básicos (cuotas y tasa de envío como datos). Creación de tenants por el SuperAdmin; onboarding del primer Admin; primer SuperAdmin por `/setup` con código de un solo uso del log de migraciones |
| Identity | ASP.NET Core Identity (cookies), login/logout, recuperación de contraseña, invitaciones, membresías en varios tenants, cambio de tenant activo (claim) |
| Autorización | Constantes de permisos por módulo, roles fijos Admin/Editor/Viewer → permisos, policy provider dinámico, `RequirePermission`, rol de plataforma SuperAdmin |
| Multi-tenancy | `ITenantContext`, `ITenantOwned`, filtro global, interceptor de TenantId, propagación del tenant a los mensajes de Wolverine, tests de aislamiento |
| Suplantación | Modo suplantación del SuperAdmin: motivo obligatorio, tiempo limitado, claims `impersonator_id`, banner en la UI |
| Auditoría núcleo | `IAuditLog` (negocio y seguridad), interceptor de cambios de entidades con valores antes y después, exclusión de campos sensibles, eventos de seguridad de todo F1. `audit_entries` **particionada** por mes + job recurrente de particiones (adelantado de F2) |
| Correo del sistema | `IEmailSender` (abstracción) + `SmtpEmailSender` → Mailpit, para invitaciones y recuperación de contraseña |
| Frontend | Setup, login, recuperación de contraseña, aceptar invitación, selector de tenant, gestión de miembros y roles, contexto `auth` del router, `usePermission`/`<Can>`, banner de suplantación, pantalla mínima de plataforma (lista de tenants y "crear tenant + invitar Admin") |
| Tests | Matriz de permisos (403), aislamiento entre tenants (404), tests de arquitectura de convenciones (todo endpoint con permiso) |

---

### F2 · Integraciones: API keys, API pública y fundación MCP

**Objetivo:** que sistemas externos y agentes de IA puedan autenticarse y operar con las mismas reglas que la UI.

| Área | Entregables |
|---|---|
| API keys | Crear, listar y revocar API keys por tenant, con permisos propios; almacenamiento con hash, comparación en tiempo constante; auditoría de seguridad |
| API pública | Convenciones de `/api/v1` para integraciones: `Idempotency-Key` (Redis), rate limiting por API key, documentación OpenAPI pública |
| Auditoría de uso | Middleware que registra el uso de la API pública y de MCP → mensajes en lote → tabla `api_request_log` **particionada** (reutiliza el job de particiones de F1) |
| OAuth 2.1 | OpenIddict sobre Identity: authorization code + PKCE, `iss` (RFC 9207), **CIMD propio** (con protección SSRF), scopes `mcp:read/write/send`, pantallas de login, selección de tenant y consentimiento |
| MCP base | `/mcp` stateless, autenticación (OAuth y API key), `[Authorize(Policy)]` en tools, permisos efectivos = permisos del usuario ∩ scopes, helper de confirmación MRTR, store de Tasks en PostgreSQL, harness de tests con `McpClient` |
| Caché | HybridCache + Redis configurado (claves por tenant) |
| Frontend | Gestión de API keys (se muestra la key una sola vez), pantalla de consentimiento OAuth, gestión de conexiones de agentes autorizados |

**Riesgo:** CIMD sobre OpenIddict es código de seguridad propio. Requiere tests específicos y `security-audit` dedicada.

---

### F3 · Plantillas

| Área | Entregables |
|---|---|
| Backend | Template + TemplateVersion (borrador → publicada, archivar y reactivar), Fluid en sandbox, validación de sintaxis y variables al guardar, caché del template parseado, vista previa renderizada con datos de ejemplo, `ITemplatesApi` (renderizar la versión publicada) |
| Storage | `IFileStorage` con almacén público (S3 privado detrás de CloudFront con OAC, dominio propio del CDN) y privado; disco en desarrollo. Imágenes de plantillas validadas por firma, con tamaño máximo y cuota por tenant |
| API pública | Paridad con MCP: listar, obtener, crear y editar plantillas, vista previa y publicar (`Idempotency-Key` en crear y publicar). Permisos delegables a integraciones por scope |
| Frontend | Listado, editor CodeMirror (HTML/Liquid) con vista previa en iframe aislado, historial de versiones, publicar, biblioteca de imágenes |
| MCP | `list_templates`, `get_template`, `create_template`, `update_template`, `render_template_preview`, `publish_template` (con confirmación), resource `template://{id}`, prompt `draft_template` |

Detalle, decisiones y desviaciones en [fase-03-plantillas.md](fase-03-plantillas.md).

---

### F4 · Dominios de envío y envío transaccional

| Área | Entregables |
|---|---|
| SendingDomains | Dominio compartido por defecto; dominio propio: identidad SESv2, registros DKIM/SPF/DMARC a configurar, job recurrente de verificación, `SendingDomainVerified` |
| Sending | EmailMessage (tabla **particionada**), `SesEmailSender` (SESv2 + configuration sets), selección de proveedor por configuración, colas Wolverine con rate limit por proveedor, reintentos transitorios vs permanentes, sanitización de headers |
| Supresión (mínimo) | `ISuppressionsApi.IsSuppressedAsync` consultado antes de enviar (la gestión completa llega en F5) |
| API pública | `POST /api/v1/messages` (transaccional, con plantilla y variables), consultar el estado de un mensaje; aplica la cuota del plan |
| Frontend | Gestión de dominios con instrucciones DNS y estado; log de mensajes transaccionales |
| MCP | `list_sending_domains`, envío transaccional si el catálogo lo define |

---

### F5 · Eventos de entrega y entregabilidad

| Área | Entregables |
|---|---|
| Eventos SES | SES → SNS → SQS → Wolverine (`WolverineFx.AmazonSqs`); validación de origen; mapeo de tipos (entrega, rebote, queja, apertura, clic, rechazo, retraso); correlación por MessageId; idempotencia; DeliveryEvent (tabla **particionada**) |
| Supresiones | Lista global y por tenant, alimentada por rebotes permanentes y quejas; gestión manual; `AddressSuppressed` |
| Desuscripción | `List-Unsubscribe` + `List-Unsubscribe-Post` (RFC 8058), endpoint público de un clic |
| Reputación | Tasas de rebote y queja por tenant con umbrales que pausan los envíos y alertan |
| Frontend | Lista de supresión, detalle de entrega por mensaje, indicadores de reputación |

---

### F6 · Contactos, listas y segmentos

| Área | Entregables |
|---|---|
| Backend | Contact (email normalizado, estado de suscripción y consentimiento), ContactList, Segment (filtro evaluado al enviar), paginación keyset, `IContactsApi` (destinatarios por lotes) |
| Importación | CSV vía `IFileStorage` → job de Wolverine: validación, deduplicación, reporte de errores; progreso en vivo |
| Exportación | CSV con protección contra CSV injection |
| Frontend | Contactos (tabla con filtros en la URL), listas, editor de segmentos, asistente de importación |
| MCP | `list_contacts`, `import_contacts` (Task MCP) |

---

### F7 · Campañas y envío masivo

| Área | Entregables |
|---|---|
| Backend | Campaign (Draft → Scheduled → Sending → Sent / Paused / Cancelled / Failed), programación con `ScheduleAsync`, fan-out en lotes (`SendCampaignBatch`), exclusión de suprimidos, cuotas del plan, pausar/reanudar/cancelar, `CampaignCompleted` |
| Tiempo real | SignalR (backplane Redis, grupos por tenant): el Worker emite el progreso y el frontend actualiza la caché de Query |
| Estadísticas | CampaignStats agregadas (enviados, entregados, rebotes, quejas, aperturas, clics) |
| Frontend | Asistente de campaña (plantilla → audiencia → remitente → programación), detalle con progreso en vivo, acciones de control |
| MCP | `list_campaigns`, `get_campaign`, `create_campaign`, `schedule_campaign` (**destructiva: MRTR + `mcp:send`**), `cancel_campaign`, `get_campaign_stats` |

**Riesgo:** rendimiento del fan-out. Se valida con una prueba de carga en F10; en esta fase, con lotes de volumen realista en staging.

---

### F8 · Analítica, reportes y visor de auditoría

| Área | Entregables |
|---|---|
| Analítica | Dashboard del tenant (volumen, entregabilidad y engagement en el tiempo), reportes por campaña, exportaciones |
| Retención | Retención configurable de `email_messages` y `delivery_events` conservando agregados; job de particiones extendido |
| Auditoría | Visor de auditoría para Admins (su tenant) con filtros por tipo, actor, entidad y fecha; retención propia de las tablas de auditoría |
| MCP | Resource de reportes, prompt "analizar rendimiento de campaña" |

---

### F9 · Consola de plataforma (SuperAdmin)

| Área | Entregables |
|---|---|
| Tenants | Suspensión y reactivación de tenants (el alta llegó en F1); vista de uso por tenant |
| Planes y cuotas | CRUD de planes y asignación a tenants; las cuotas se aplican en F4/F7 |
| Suplantación | UI para iniciar y terminar la suplantación (motivo, duración) e historial |
| Auditoría global | Visor de auditoría transversal a todos los tenants |
| Salud de la plataforma | Reputación global, colas de Wolverine y mensajes en la cola de errores (reprocesar o descartar) |

---

### F10 · Salida a producción

| Área | Entregables |
|---|---|
| Seguridad | `security-audit` completa del código, revisión de headers y CSP, contenedores sin root, rotación de secretos, cifrado en reposo de las claves de Data Protection, MFA (TOTP) para cuentas de plataforma y tenants (diferido de F1; si se requiere antes, se adelanta a F9) |
| Rendimiento | Prueba de carga del envío masivo (fan-out, rate limit, colas), índices y consultas, tamaño de lotes |
| Infraestructura | Producción en Dokploy: PostgreSQL y Redis gestionados, backups y restauración probada, salida de SES sandbox, recursos SNS/SQS/S3 y configuration sets, CloudFront con OAC y el dominio del CDN de imágenes (automatización de lo que F3 configura a mano) |
| Observabilidad | Exportación OTLP a un backend de producción, alertas (colas, errores, reputación) |
| Calidad | Suite E2E completa en CI, despliegue a producción con aprobación manual |
| Operación | Runbooks: incidentes de entregabilidad, cola de errores, restauración |

## 4. Trazabilidad del alcance

Cada decisión de la sesión de definición, con la fase en que se implementa:

| Decisión / requisito | Fase(s) |
|---|---|
| Monolito modular, slices, Contracts, ArchUnitNET | F0 (base) → todas |
| Result pattern, FluentValidation, ProblemDetails | F0 |
| Wolverine: outbox, colas, reintentos, programación, rate limit | F0 (base), F4, F7 |
| PostgreSQL + EF Core, snake_case, `xmin`, Guid v7 | F0 |
| MigrationService | F0 (ya existe) |
| Particiones mensuales + retención | F1 (primera: auditoría), F2, F4, F5, F8 |
| Multi-tenant BD compartida + tests de aislamiento | F1 → todas |
| SuperAdmin + suplantación auditada | F1 (backend), F9 (consola) |
| Roles fijos + permisos, membresías en varios tenants | F1 |
| Auditoría: cambios de entidades y seguridad | F1 |
| Auditoría: acciones de negocio | F1 (API) → cada fase funcional |
| Auditoría: uso de la API pública y MCP | F2 |
| Visor de auditoría (tenant y global) | F8, F9 |
| Identity + API keys | F1, F2 |
| OpenIddict + CIMD, scopes MCP | F2 |
| Servidor MCP: Tools, Resources, Prompts, Tasks, MRTR | F2 (base) → F3–F8 (catálogo) |
| Plantillas Liquid (Fluid) + editor + vista previa | F3 |
| `IFileStorage` S3/disco | F3 |
| Multi-proveedor, SES primero | F1 (SMTP), F4 (SES) |
| Dominio compartido + dominio propio verificado | F4 |
| Eventos SES por SNS → SQS | F5 |
| Tracking de SES (configuration sets) | F4 (configuración), F5 (eventos) |
| Supresión, List-Unsubscribe, reputación | F4 (mínimo), F5 |
| Contactos, importación CSV, segmentos | F6 |
| Campañas, lotes, progreso en tiempo real (SignalR) | F7 |
| HybridCache + Redis | F2 |
| Idempotencia y rate limiting de la API pública | F2 |
| Planes y cuotas | F1 (modelo), F4/F7 (aplicación), F9 (gestión) |
| OpenTelemetry + Aspire | F0, F10 (producción) |
| Frontend: shadcn, TanStack, Orval, tema claro/oscuro | F0 (base) → todas |
| Tests: xUnit v3, Testcontainers, Vitest, MSW, Playwright | F0 (base) → todas |
| CI/CD: GitHub Actions → GHCR → Dokploy, CodeQL, escaneo | F0 (CI + staging), F10 (producción) |
| `slice-compliance` + `security-audit` por feature | Todas |

## 5. Riesgos y puntos abiertos

| # | Riesgo / punto abierto | Fase | Mitigación |
|---|---|---|---|
| 1 | CIMD propio sobre OpenIddict (seguridad y SSRF) | F2 | Tests dedicados, auditoría focalizada, revisar si OpenIddict lo soporta nativamente antes de construir |
| 2 | Algún cliente MCP objetivo todavía exige DCR | F2 | Verificar con los clientes reales al iniciar F2 |
| 3 | Salida de SES sandbox (aprobación de AWS) | F4–F10 | Solicitarla temprano, con política de rebotes y quejas documentada |
| 4 | Rendimiento del fan-out masivo y límites de SES | F7, F10 | Lotes configurables, rate limit por proveedor, prueba de carga |
| 5 | Crecimiento de las tablas de eventos | F4, F5, F8 | Particiones mensuales + retención desde la creación de la tabla |
| 6 | Paquetes MCP sin target net11.0 (usan net10.0) | F2 | Funciona por compatibilidad; vigilar las versiones del SDK |
| 7 | VPS para staging aún no disponible (confirmado en F0) | F0 → F1 | Despliegue inicial en Docker Desktop con el mismo compose; staging se activa con el secret `DOKPLOY_WEBHOOK_URL` sin cambiar código |

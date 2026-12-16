# Plan F1 · Plataforma SaaS: tenants, identidad, permisos y auditoría núcleo

> Al aprobarse, este contenido se guarda como `.claude/plan/fase-01-plataforma-saas.md`. La implementación empieza solo con tu "autorizado".

## Context

F0 dejó el esqueleto ejecutable: kernel, persistencia, Wolverine, hosts, compose de Aspire, CI/CD y el módulo temporal `Samples`. Hoy todo endpoint es anónimo y no existe el concepto de tenant.

F1 convierte el esqueleto en una plataforma SaaS (sección F1 de `00-plan-maestro.md`):
- usuarios autenticados que operan dentro de un tenant activo;
- autorización por permisos, aislamiento por tenant y auditoría de todo.

También cierra dos pendientes de F0:
- **Cabeceras de seguridad**, junto con el login. Es el hallazgo Baja de `security-audit`.
- **Eliminar el módulo `Samples`** al cerrar F1, con la migración `RemoveSamples`.

**Resultado esperado:**
1. Un despliegue nuevo se inicializa en `/setup` con su primer SuperAdmin.
2. El SuperAdmin crea un tenant e invita a su Admin.
3. El Admin recibe el correo (Mailpit), acepta e invita a otros usuarios con roles.
4. Cada quien ve y hace solo lo que su permiso permite, sin ver nada de otro tenant, y todo queda auditado.

## Decisiones

| Tema | Decisión |
|---|---|
| Primer SuperAdmin | **Pantalla `/setup`** (decidido en la entrevista). Para evitar que el primero en llegar se quede con la plataforma, `/setup` exige un **código de un solo uso**: MigrationService lo genera mientras no exista un SuperAdmin, guarda solo su hash en BD con 24 h de expiración y lo escribe en su log (dashboard de Aspire o `docker compose logs migrations`). Tras crear el SuperAdmin, `/setup` queda cerrado para siempre. |
| Auditoría | Tabla `audit_entries` **particionada por mes desde F1**, con partición `DEFAULT` de respaldo. El job que crea las particiones se adelanta de F2 a F1. La retención con `DROP` queda para F8. |
| UI de plataforma | **Pantalla mínima en F1:** lista de tenants y "crear tenant + invitar Admin". Suspensión, planes y suplantación desde la UI siguen en F9. |
| MFA | **Fuera de F1.** Se agenda en el plan maestro para F9 o F10. Compensan: lockout, rate limit y auditoría de cada login. |
| Identity sin `IdentityDbContext` | `AppDbContext` sigue sin depender de los módulos (lo exige `Infrastructure_ShouldNotDependOnModules`). El módulo Identity mapea las tablas de Identity con sus `IEntityTypeConfiguration` y registra el store explícito (`UserOnlyStore<User, AppDbContext, Guid>`): `AddIdentityCore`, sin roles de Identity. La documentación de Microsoft avala registrar el store a mano cuando el contexto no hereda de `IdentityDbContext`. |
| Roles | Membresía con rol fijo de tenant (Admin, Editor, Viewer). El SuperAdmin es un `PlatformRole` del usuario, no un rol de Identity. Ambos se traducen a permisos en `RolePermissions`. |
| Sesión y permisos | Cookie de Identity con los claims `tenant_id`, `permission` (uno por permiso) e `impersonator_id`. **`SecurityStampValidator` cada 1 min:** al cambiar el rol o quitar una membresía se actualiza el security stamp, y la cookie se reemite con los permisos frescos o se invalida. Cuando un permiso cambia, deja de valer en menos de 1 minuto. |
| CSRF | Protección automática de .NET 11 (`Sec-Fetch-Site`/`Origin`). Para JSON solo deja registrado el veredicto, así que un filtro global **rechaza** las peticiones que cambian estado autenticadas con cookie cuando el veredicto es negativo. Se verifica al implementar; si no basta, se pasa a token `XSRF-TOKEN` en un header desde `http.ts`. |
| Claves de Data Protection | En PostgreSQL (`PersistKeysToDbContext`). Las cookies y los tokens de restablecimiento sobreviven reinicios y sirven con varias réplicas. Cifrar las claves en reposo queda para F10. |
| Correos del sistema | `IEmailSender` + `SmtpEmailSender` (MailKit → Mailpit). La Api encola por el outbox un mensaje `SendSystemEmail` y el Worker lo envía. Las plantillas de invitación y restablecimiento van en código, con HTML codificado; las plantillas Liquid llegan en F3. |
| Membresías entre tenants | `Membership` e `Invitation` son `ITenantOwned`. Solo dos lecturas cruzan tenants, y son funciones de plataforma en una lista permitida que vigila un test de arquitectura: "mis membresías" (selector de tenant) y "buscar invitación por token" (aceptar). |
| Alta de tenant → invitación | `CreateTenant` publica `TenantCreated(tenantId, adminEmail)` (evento de integración en `Tenants/Contracts`). Identity lo escucha, crea la invitación de Admin y encola el correo. Sin dependencia directa entre módulos. |
| Planes | `Plan` en Tenants con sus límites (`MonthlyEmailQuota`, `MaxSendRatePerMinute`). El plan "Básico" se siembra de forma idempotente en MigrationService (skill `migrations`, regla 9). El CRUD queda para F9. |

## Orden de construcción

Cada bloque compila y deja sus tests en verde. Los commits van por bloque en `dev`. Los casos de uso siguen `feature-workflow` y cierran con `slice-compliance` + `security-audit`.

### B1 · Kernel multi-tenant y de auditoría (`Core/Shared`)
- `ITenantOwned` (`TenantId`).
- `ITenantContext`: `TenantId?`, `UserId?`, `ImpersonatorId?`, `IsAuthenticated`, `HasPermission(string)`.
- `IAuditLog`: `RecordBusiness(action, entityType, entityId, data)` y `RecordSecurity(action, data)`.
- Atributo `[AuditIgnore]`.
- `RequirePermission(this RouteHandlerBuilder, string)` como extensión. Su implementación vive en Infrastructure/Auth.

### B2 · Multi-tenancy (`Infrastructure/Persistence`, `Infrastructure/Tenancy`)
- `AppDbContext` recibe `ITenantContext` y aplica un filtro global a todo `ITenantOwned`. Sin tenant en contexto, devuelve cero filas (falla cerrado).
- `TenantInterceptor`: asigna `TenantId` al insertar y rechaza modificar filas de otro tenant.
- `HttpTenantContext`: toma los datos de los claims de la petición.
- Propagación del tenant en Wolverine:
  - al publicar, el envelope lleva `TenantId` (y `UserId` y `ImpersonatorId` como headers);
  - en el Worker, un middleware restablece `ITenantContext` desde el envelope.
- Índices de las tablas de tenant con `tenant_id` como primera columna.

### B3 · Módulo Audit (`Modules/Audit`)
- **Tabla `audit_entries`:**
  - columnas: `kind` (EntityChange, Business, Security), `action`, `tenant_id?`, `user_id?`, `impersonator_id?`, `entity_type?`, `entity_id?`, `data jsonb`, `ip`, `correlation_id`, `occurred_at`;
  - PK `(id, occurred_at)`, `PARTITION BY RANGE (occurred_at)`, partición `DEFAULT` y particiones del mes actual y los dos siguientes;
  - se crea en la migración con `migrationBuilder.Sql`.
- **`AuditTrailInterceptor`:** registra el antes y después en JSON de las entidades `IAuditable`, omite las propiedades `[AuditIgnore]` y escribe en el mismo `SaveChanges`.
- **`AuditLog : IAuditLog`:** completa tenant, usuario, suplantador, IP y trace id desde `ITenantContext`, `IHttpContextAccessor` y `Activity`.
- **Job `MaintainAuditPartitions`:** recurrente en el Worker, crea las particiones de los próximos 3 meses. Es idempotente y deja la retención como punto de extensión para F8.
- Solo inserción: no hay endpoints de edición ni de borrado.

### B4 · Autenticación y autorización (`Infrastructure/Auth`)
- **Identity:** `AddIdentityCore<User>`, store explícito, contraseña de 12 caracteres como mínimo, lockout tras 5 intentos durante 15 minutos, email único.
- **Cookie:** `HttpOnly`, `Secure`, `SameSite=Lax`, expiración deslizante de 8 h. Responde 401/403 sin redirecciones en `/api`.
- **Claims:** `UserClaimsPrincipalFactory` propio que agrega `tenant_id`, `permission` e `impersonator_id`. `SecurityStampValidator` con intervalo de 1 min y `OnRefreshingPrincipal`, que conserva el tenant y recalcula los permisos.
- **Permisos:**
  - `RolePermissions`: Admin, Editor y Viewer → permisos de tenant; SuperAdmin → permisos `platform.*`;
  - `PermissionPolicyProvider`: crea una policy por nombre de permiso;
  - `RequirePermission`.
- **CSRF:** filtro global que hace cumplir el veredicto automático de .NET 11 en las peticiones que cambian estado autenticadas con cookie.
- **Rate limiting** (en memoria, por IP): policy `auth` para login, recuperación, restablecimiento, setup y aceptar invitación. Responde 429 con ProblemDetails.
- **Forwarded headers:** confía solo en las redes configuradas (`ForwardedHeaders:KnownNetworks`), para que la IP real llegue al rate limit y a la auditoría detrás de Traefik/Dokploy.
- **Data Protection:** `AppDbContext : IDataProtectionKeyContext`. Requiere el paquete `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` en CPM.
- **Cabeceras de seguridad** (pendiente de F0), con un middleware en `Infrastructure/Http`:
  - `Strict-Transport-Security` (fuera de Development);
  - `X-Content-Type-Options: nosniff`;
  - `Referrer-Policy: strict-origin-when-cross-origin`;
  - `Permissions-Policy`;
  - `Content-Security-Policy` con `default-src 'self'`, `frame-ancestors 'none'`, `object-src 'none'`, `base-uri 'self'` y `style-src 'self' 'unsafe-inline'`. Lo último lo exigen los estilos inline de Radix; los scripts no llevan `unsafe-inline`.

### B5 · Correo del sistema (`Infrastructure/Email`)
- `IEmailSender`, `OutgoingEmail` y `SendResult`.
- `SmtpEmailSender` con MailKit. Las Options se validan al arrancar: `Email:Provider=Smtp`, host, puerto y remitente.
- Rechaza CR/LF en asunto, remitente y nombres.
- Mensaje `SendSystemEmail` con su handler en el Worker y reintentos para errores transitorios.
- Los enlaces se construyen con `App:PublicBaseUrl`. Es un parámetro de AppHost; en local vale `http://localhost:8180` o la URL de la SPA.

### B6 · Módulo Tenants (`Modules/Tenants`)
- **Entidades** (`IAuditable`, no `ITenantOwned`):
  - `Tenant`: `Name`, `Slug` único, `Status` (Active o Suspended) y `PlanId`;
  - `Plan`.
- **Contracts:**
  - `TenantsPermissions` (`platform.tenants.read`, `platform.tenants.create`);
  - `ITenantsApi` (`GetAsync`, `IsActiveAsync`);
  - `TenantCreated`.
- **Casos de uso:** `CreateTenant` (nombre, plan y email del Admin), `ListTenants` (cursor) y `ListPlans`.
- **Semilla:** el plan "Básico", sembrado de forma idempotente en `DatabaseMigrator`.
- **Regla:** un tenant suspendido no permite seleccionarlo ni operar en él. Se comprueba en `SwitchTenant` y en la validación de la cookie.

### B7 · Módulo Identity (`Modules/Identity`)
- **Entidades:**
  - `User : IdentityUser<Guid>`: `DisplayName`, `PlatformRole` (None o SuperAdmin) y `CreatedAt`. Los cambios del usuario se auditan como eventos de seguridad, no con el diff del interceptor.
  - `Membership` (`ITenantOwned`, `IAuditable`): `UserId` y `Role`. Regla: no se puede quitar ni degradar al último Admin.
  - `Invitation` (`ITenantOwned`, `IAuditable`): email normalizado, rol, hash SHA-256 del token, `ExpiresAt` a 7 días, `AcceptedAt` y `RevokedAt`.
  - `SetupState`: hash del código de setup, expiración y fecha de uso.
- **Contracts:** `IdentityPermissions` (`identity.members.read`, `identity.members.invite`, `identity.members.manage`) e `IIdentityApi`.
- **Casos de uso:**

| Grupo | Casos de uso | Acceso |
|---|---|---|
| Setup | `GetSetupStatus`, `CompleteSetup` (código + email + nombre + contraseña) | Anónimo, rate limit; se cierra tras usarse |
| Sesión | `Login`, `Logout`, `GetMe` (usuario, tenant activo, permisos, membresías, suplantación), `SwitchTenant`, `ChangePassword` | Login anónimo con rate limit; el resto autenticado |
| Contraseña | `ForgotPassword` (siempre 202: no revela si el email existe), `ResetPassword` | Anónimo, rate limit |
| Miembros | `ListMembers`, `ChangeMemberRole`, `RemoveMember` | `identity.members.read` y `identity.members.manage` |
| Invitaciones | `InviteMember`, `ListInvitations`, `RevokeInvitation`, `GetInvitation` (por token), `AcceptInvitation` (usuario nuevo: nombre y contraseña; usuario existente: con sesión iniciada) | Invitar con `identity.members.invite`; consultar y aceptar anónimo con rate limit |
| Plataforma | Handler de `TenantCreated` → invitación de Admin | Interno (Worker) |
| Suplantación | `StartImpersonation` (tenant, motivo obligatorio, duración de 60 min como máximo) y `EndImpersonation`. Durante la suplantación se tienen los permisos de Admin del tenant y los claims `impersonator_id` y `impersonation_expires_at`. | SuperAdmin; solo API en F1, la UI llega en F9 |

- **Auditoría de seguridad:**
  - `security.login.succeeded` / `failed` / `locked_out`, `security.logout`;
  - `security.password.reset_requested` / `reset` / `changed`;
  - `security.setup.completed`;
  - `security.membership.role_changed` / `removed`, `security.invitation.created` / `accepted` / `revoked`;
  - `security.impersonation.started` / `ended`;
  - `security.tenant.switched`.
- **Código de setup:** lo genera `DatabaseMigrator` cuando no hay SuperAdmin. Se guarda el hash, se registra el código en el log una vez y se regenera en cada ejecución mientras siga sin SuperAdmin.

### B8 · Hosts y AppHost
- **Api:** solo composición.
  - Registra: `AddAuth`, cabeceras, rate limiter, forwarded headers, `AddModules(Tenants, Identity, Audit, Samples)`.
  - Orden del pipeline: forwarded headers → cabeceras → autenticación → CSRF → autorización → rate limiter.
- **Worker:** middleware de tenant, `SendSystemEmail`, job de particiones y `AddModules`.
- **MigrationService:** semilla de planes y código de setup.
- **AppHost:**
  - parámetro `public-base-url` y `Email__*` hacia Mailpit, para Api y Worker;
  - `ForwardedHeaders__KnownNetworks` en el compose, con la red de Docker.

### B9 · Frontend (`src/Web`)
- **Router:**
  - `RouterContext.auth` se carga desde `GET /api/v1/identity/me`;
  - `_app.beforeLoad` exige sesión, redirige a `/login?redirect=` y, si hace falta, a `/setup` o a `/select-tenant`;
  - `requirePermission`, `usePermission` y `<Can>` en `src/lib/permissions.ts`;
  - `redirect` solo acepta rutas locales (empiezan con `/` y no con `//`), para evitar redirecciones abiertas;
  - en `http.ts`, el 401 de `/me` no redirige en las páginas de `_auth`.
- **Layout `_auth`:** `/setup`, `/login`, `/forgot-password`, `/reset-password`, `/invitations/$token`.
- **Layout `_app`:**
  - selector de tenant en la cabecera del sidebar;
  - menú de usuario con cambiar contraseña y cerrar sesión;
  - banner de suplantación con el tiempo restante y el botón "Terminar";
  - `/select-tenant`.
- **Módulos:**
  - `modules/identity`: miembros (tabla, cambiar rol, quitar), invitaciones (invitar en un diálogo, revocar) y formularios de sesión;
  - `modules/tenants`: `/platform/tenants` con lista y "Crear tenant", visible solo con `platform.tenants.read`.
- **Navegación:** las entradas declaran su permiso y el sidebar oculta las que no corresponden.

### B10 · Tests
- **Unitarios:**
  - reglas de `Membership` (último Admin), de `Invitation` (expirada, revocada, ya aceptada) y de `Tenant` (suspendido);
  - `RolePermissions`, validadores y normalización del email.
- **Integración:** `ApiFactory` gana `ClientAs(tenant, role)` y `SuperAdminClient()` (usuarios sembrados con login real por cookie). Casos:
  - **Matriz de permisos:** cada endpoint × rol sin permiso → 403.
  - **Aislamiento:** un recurso del tenant A pedido desde el tenant B → 404 (miembros e invitaciones).
  - **Setup:** sin código → 400; con el código correcto → 201; una segunda vez → 409.
  - **Login:** correcto, incorrecto y bloqueo de la cuenta, cada uno auditado; 429 del rate limit.
  - **CSRF:** un `POST` con cookie y `Sec-Fetch-Site: cross-site` es rechazado.
  - **Cabeceras de seguridad** presentes.
  - **Recuperación de contraseña:** no revela si el email existe; el token de un solo uso funciona.
  - **Invitaciones:** usuario nuevo y existente, token inválido o expirado, último Admin.
  - **Suplantación:** claims, expiración y auditoría con `ImpersonatorId`.
  - **Permisos frescos:** tras un cambio de rol, la cookie deja de servir dentro del intervalo (con `FakeTimeProvider`).
  - **Tenant en Wolverine:** el handler del Worker ve el tenant del envelope.
  - **Auditoría:** el diff del interceptor sin campos `[AuditIgnore]`; el job crea las particiones.
  - **Correos:** `SendSystemEmail` llega por SMTP (contenedor de Mailpit en Testcontainers, o un `IEmailSender` falso con verificación del mensaje encolado).
- **Arquitectura:**
  - todo `ITenantOwned` tiene filtro global;
  - `IgnoreQueryFilters` solo aparece en la lista permitida;
  - no hay `[Authorize(Roles)]` ni `IsInRole`;
  - los permisos son constantes de `<Module>Permissions`.
- **Frontend (Vitest + MSW):** formularios de login, setup, invitación y restablecimiento (éxito, 400, 429), `<Can>`, guarda de `redirect` local, selector de tenant y banner.
- **E2E (Playwright):** un `global-setup` obtiene el código de setup del log de `migrations` (compose o Aspire) y lee los correos de Mailpit por su API (`127.0.0.1:8025/api/v1`). Flujos:
  1. setup → SuperAdmin crea un tenant → invitación en Mailpit → el Admin acepta y entra;
  2. el Admin invita a un Viewer → el Viewer no ve las acciones de administración y `/settings/members` lo lleva a `/forbidden`;
  3. olvidé mi contraseña → correo → restablecer → login;
  4. cambio de tenant con dos membresías.

### B11 · Cierre: eliminar `Samples` (pendiente de F0)
- Borrar:
  - `Core/Modules/Samples`, su registro en Api, el parámetro `samples-enabled` y `Samples__Enabled` del AppHost;
  - `src/Web/src/modules/samples`, las rutas `_app/samples`, la entrada del menú y `e2e/samples-notes.spec.ts`;
  - los tests unitarios y de integración de Samples.
- Crear la migración `RemoveSamples`, que borra la tabla `note`, y regenerar el código de Wolverine (`codegen write`), el OpenAPI y Orval.
- El job E2E del CI pasa a correr los flujos de F1.

### B12 · Documentación y skills
| Archivo | Cambio |
|---|---|
| `authentication` | Flujo `/setup` con código de un solo uso; CSRF automático de .NET 11 en lugar del token; Identity sin `IdentityDbContext`; Data Protection en BD |
| `authorization` | `SecurityStampValidator` de 1 min; `PlatformRole` |
| `multitenancy` | Lista permitida de lecturas cruzadas; propagación por el envelope |
| `auditing`, `migrations` | `audit_entries` particionada; job de particiones en F1 |
| `email-domain` | Entidades `Invitation` y `SetupState` de Identity |
| `email-sending` | `SendSystemEmail` para correos del sistema |
| `CLAUDE.md`, plan maestro | MFA a F9/F10; job de particiones a F1; pantalla mínima de plataforma en F1 |

## Archivos críticos

| Archivo | Acción |
|---|---|
| `src/Core/Shared/{ITenantOwned,ITenantContext,IAuditLog,AuditIgnoreAttribute}.cs` | Nuevos |
| `src/Core/Infrastructure/Persistence/AppDbContext.cs` | Filtro de tenant, `IDataProtectionKeyContext` |
| `src/Core/Infrastructure/Persistence/{AuditableInterceptor,DatabaseMigrator}.cs` | `CreatedBy`/`UpdatedBy` desde el contexto; semillas y código de setup |
| `src/Core/Infrastructure/{Auth,Tenancy,Email}/**`, `src/Core/Infrastructure/Http/SecurityHeaders*.cs` | Nuevos |
| `src/Core/Infrastructure/Messaging/MessagingExtensions.cs` | Propagación del tenant y job recurrente |
| `src/Core/Modules/{Audit,Tenants,Identity}/**` | Nuevos módulos |
| `src/Api/Program.cs`, `src/Worker/Program.cs`, `src/AppHost/AppHost.cs` | Composición y parámetros |
| `tests/IntegrationTests/Infrastructure/ApiFactory.cs` | Clientes autenticados por tenant y rol |
| `src/Web/src/routes/{__root,_auth,_app}*`, `src/Web/src/lib/permissions.ts`, `src/Web/src/api/http.ts` | Sesión, guardas y permisos |
| `src/Web/src/modules/{identity,tenants}/**`, `src/Web/e2e/**` | Pantallas y E2E |

**Se reutiliza:**
- `Result`/`Error`/`ToHttpResult` y `WithValidation` (`src/Core/Shared`), `CursorPage` (`Shared/Pagination`);
- `IDbContextOutbox` en los handlers y `ApiExceptionHandler`;
- `ApiFactory` + Respawn + `FakeTimeProvider` (`tests/IntegrationTests/Infrastructure`);
- `customFetch`/`toFieldErrors` (`src/Web/src/api/http.ts`);
- `StatusPage`, `ForbiddenPage`, `PageHeader` y el sidebar de F0 (`src/Web/src/components`).

## Verificación (definición de terminado de F1)

1. **Backend:** `dotnet build` con 0 warnings; `dotnet test --solution Email.slnx` en verde (unitarios, integración y arquitectura).
2. **Frontend:** `npm run api:generate` sin diferencias; typecheck, lint, format y `npm test`.
3. **`aspire run`:**
   - el código de setup aparece en el log de `migrations` y `/setup` crea el SuperAdmin;
   - al crear un tenant, el correo llega a Mailpit; aceptar la invitación permite entrar como Admin;
   - las acciones quedan en `audit_entries`.
4. **E2E:** `npm run test:e2e` contra `aspire run` y contra el compose (`aspire deploy --environment local`).
5. **Cabeceras:** `curl -I http://localhost:8180/` muestra CSP, `nosniff`, `Referrer-Policy` y `Permissions-Policy`.
6. **`slice-compliance`** sin ❌ en cada caso de uso, y una `security-audit` dedicada a autenticación, CSRF, setup, invitaciones y suplantación.
7. **`Samples` eliminado:** `RemoveSamples` aplicada, sin referencias en el código y E2E de F1 en el CI.
8. **GitHub:** PR `dev` → `main` con CI y CodeQL en verde; el release publica las imágenes.

## Riesgos y puntos abiertos

| # | Punto | Mitigación |
|---|---|---|
| 1 | El veredicto CSRF automático de .NET 11 podría no estar disponible para endpoints JSON tal como se espera | Se verifica con un test de integración al empezar B4; si falla, se usa el token `XSRF-TOKEN` en un header |
| 2 | Identity sin `IdentityDbContext` (mapeo y store manuales) | Comparar la migración con el esquema estándar de Identity; tests de login y restablecimiento |
| 3 | `OnRefreshingPrincipal` debe conservar el tenant y recalcular los permisos | Test con `FakeTimeProvider` que avanza el intervalo |
| 4 | El código de setup queda en los logs | Un solo uso, expira a las 24 h y solo existe mientras no haya SuperAdmin |
| 5 | Claves de Data Protection sin cifrar en reposo | Aceptado hasta F10 (certificado o KMS) |
| 6 | IP real detrás de Traefik/Dokploy | `KnownNetworks` configurable; se revisa al activar staging |
| 7 | Rate limit en memoria con varias réplicas | Hoy hay una sola réplica de Api; en F2 pasa a Redis junto con el de la API pública |

## Desviaciones durante la implementación

| Tema | Plan | Implementado | Motivo |
|---|---|---|---|
| CSRF | Protección automática de .NET 11 + filtro que aplica su veredicto | Middleware propio con Fetch Metadata (`CsrfProtectionMiddleware`): `Sec-Fetch-Site` debe ser `same-origin`/`none`; sin él, `Origin` debe coincidir con el host | El SDK 11.0.101 no trae la protección automática (verificado por reflexión). Equivale a la recomendación de OWASP y no necesita token en la SPA |
| Sesión en el frontend | `GET /api/v1/identity/me` | `GET /api/v1/identity/session`: anónimo, devuelve también `setupRequired` | Un solo endpoint decide entre `/setup`, `/login` y la app |
| Enlaces de correo | `/invitations/$token` | `/invitations/accept#token=...` y `/reset-password#user=...&token=...` | El fragmento no llega al servidor ni a sus logs; la SPA envía el token en el cuerpo de un POST |
| Ubicación de `RolePermissions` | `Infrastructure/Auth` | `Core.Modules.Identity.RolePermissions` | Usa los `Contracts` de cada módulo; Infrastructure no puede depender de módulos (test de arquitectura) |
| Tenant | `Slug` único | Sin slug; el nombre es único | Nada lo usa aún; se agrega cuando haya URLs o subdominios por tenant |
| Propagación por el envelope | `TenantId` + `UserId` e `ImpersonatorId` como headers | Solo `TenantId` (outbox con `DbContextOutbox.TenantId` + `TenantContextMiddleware`) | Los handlers de F1 son de sistema; el usuario se agrega cuando un handler lo necesite para auditar |
| Contexto de tenant en Wolverine | Inyección por constructor | `opts.ServiceLocationPolicy = AlwaysAllowed` | Los servicios de los módulos son internos y el contexto de tenant es una instancia con dos interfaces: el código generado los pide al contenedor del scope |
| Identity | Store explícito | Además `AutoSaveChanges = false`: un handler hace una sola operación de `UserManager` que actualice al usuario | Dos operaciones seguidas rompían el `ConcurrencyStamp` (caso `ResetPassword`) |
| Data Protection | Claves en PostgreSQL para todos los hosts | Api y Worker en PostgreSQL; MigrationService en memoria (`AddPersistence(persistDataProtectionKeys: false)`) | El MigrationService no emite cookies ni tokens y arranca antes de que exista la tabla (error en el primer despliegue) |
| Forwarded headers en el compose | `ForwardedHeaders__KnownNetworks` con la red de Docker | Configurable (`ForwardedHeaders:KnownNetworks`), sin valor en el compose | En local no hay proxy delante de la Api; se define al activar staging detrás de Traefik (riesgo 6) |
| `IIdentityApi` | Contrato público de Identity | No se creó | Ningún otro módulo lo necesita todavía |
| Mailpit | Puerto dinámico en `aspire run` | Puerto fijo `8025` también en `aspire run` (`WithHttpHostPort`) | Los E2E leen los correos por la API de Mailpit en la misma URL en ambos entornos |
| E2E | Sesión por rol con `storageState` | `global-setup` completa `/setup`; cada test crea su tenant y sus usuarios por la UI | Los usuarios nacen de invitaciones; así cada test es independiente y repetible sobre una base persistente |
| Límite de intentos en E2E | — | El despliegue de los E2E sube `auth-rate-limit` a 1000 con `AUTH_RATE_LIMIT` (el AppHost lo usa como valor del parámetro; `Parameters__auth-rate-limit` no se aplicó en `aspire deploy`) | Todas las pruebas salen de la misma IP; el valor por defecto (20/min) se mantiene |
| MFA | F9 o F10 | F10 (Seguridad), adelantable a F9 | Se agrupa con el resto del endurecimiento previo a producción |

## Hallazgos corregidos durante la verificación

- `customFetch` fallaba con respuestas `202` sin cuerpo (`ForgotPassword`): ahora cualquier éxito sin cuerpo devuelve `undefined` (test en `http.test.ts` y `forgot-password-form.test.tsx`).
- El primer despliegue registraba errores de `data_protection_keys` en el MigrationService (ver Data Protection).
- `security-audit` (Media): la cookie usaba `SecurePolicy = SameAsRequest`; detrás del proxy TLS, sin confiar en `X-Forwarded-Proto`, habría salido sin `Secure`. Ahora es `Always` (los navegadores la aceptan en `http://localhost`) y los clientes de los tests de integración usan `https://localhost` (`Login_IssuesAnHttpOnlySecureLaxCookie`).
- `security-audit` (Media): `safeRedirect` aceptaba `/` + tab + `/sitio`, que el navegador convierte en `//sitio` (redirección abierta tras el login). Ahora rechaza `\` y caracteres de control (tests en `permissions.test.ts`).
- `security-audit` (Media, pendiente de staging): sin `ForwardedHeaders:KnownNetworks`, detrás de Traefik todas las peticiones comparten la IP del proxy y el límite de intentos sería global (un atacante bloquearía el login de todos). Se configura al activar staging (riesgo 6).

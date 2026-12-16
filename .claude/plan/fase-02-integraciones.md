# F2 · Integraciones

## Alcance y decisiones

La [fase 2 del plan maestro](00-plan-maestro.md) incorpora autenticación para terceros y una consulta real de solo lectura. REST y MCP llaman a `GetIntegrationIdentity.Handler`. El resultado contiene el tenant, el tipo e identificador de la credencial y los permisos efectivos. Las operaciones de escritura, confirmación y larga duración usadas para probar la infraestructura se mantienen en los proyectos de tests.

| Decisión | Comportamiento |
|---|---|
| Claves de API | Solo Admin crea, lista y revoca las claves del tenant. La clave sobrevive a la salida o cambio de rol del creador. Se desactiva al vencer, revocarse o quedar inactivo el tenant. La suplantación de soporte no otorga permisos de integración. |
| OAuth | Cada miembro autoriza y revoca sus propias conexiones en el tenant seleccionado. Se comprueban el tenant activo, la membresía original, el usuario, el cliente y la autorización en cada uso. |
| Identidad del cliente | Se admite cualquier cliente público que presente un documento CIMD válido bajo las restricciones de seguridad indicadas abajo. Se requiere consentimiento explícito. |
| Duración | Acceso de 15 minutos. Con `offline_access` y soporte de renovación declarado en CIMD, el refresh token rota y el plazo absoluto termina a los 30 días. |
| Clientes | Se valida el SDK con `McpClient` y un cliente de pruebas CIMD. DCR (Dynamic Client Registration, registro dinámico de clientes) permite solicitar un identificador al servidor mediante un endpoint de registro. Los clientes elegidos pueden usar CIMD, donde la URL HTTPS del documento es el identificador. Se evita mantener otro mecanismo de registro y sus controles de abuso. Un cliente que solo admita DCR requerirá una decisión adicional. |

## Plan de implementación y verificación

| Bloque | Entrega | Evidencia |
|---|---|---|
| B1 | HybridCache y Redis para Api y Worker, límites distribuidos | `CacheExtensions`, `IntegrationLimits`, `ApiFactory` con Redis y PostgreSQL |
| B2 | Permisos, clave por tenant, control de vencimiento y esquema Bearer | `ApiKey`, `ApiKeyAuthentication`, `RolePermissions`, `SessionClaims` |
| B3 | Crear, listar y revocar claves | `CreateApiKey`, `ListApiKeys`, `RevokeApiKey`, `ApiKeysTests` |
| B4 | Lectura REST, OpenAPI externo, idempotencia de escrituras futuras | `GetIntegrationIdentity`, `PublicDocument`, `IdempotencyMiddleware` |
| B5 | Auditoría de uso y métricas sin secretos | `UsageMiddleware`, `RecordApiRequestHandler`, `AuditPartitions`, medidor `Email.Integrations` |
| B6 | OpenIddict, descubrimiento, código de autorización, PKCE S256 y recurso MCP | `OAuthHosting`, `OAuthEndpoints`, `OAuthTests` |
| B7 | Validar CIMD y restringir la descarga | `CimdResolver`, `CimdValidation`, `CimdTests` |
| B8 | Consentimiento, listado de conexiones, autorización y revocación | `AuthorizationConsent`, `ListAuthorizedConnections`, `RevokeAuthorizedConnection`, `OAuthAccess` |
| B9 | Transporte MCP stateless y permiso por herramienta | `McpHosting`, `IdentityTools`, pruebas con API key y OAuth |
| B10 | Confirmación MRTR y persistencia de tareas | `McpConfirmation`, `PostgresTaskStore`, `ExpireMcpTasksHandler`, `McpHarnessTests` |
| B11 | Pantallas, navegación, contrato generado y navegador | `api-keys.tsx`, `connections.tsx`, `api-keys.spec.ts`, `OAuthBrowserTests` |
| B12 | Migraciones, código generado, CI y despliegue | `MigrationService`, AppHost, Wolverine, Orval y `.github/workflows/ci.yml` |

## Contratos

| Ruta u operación | Acceso |
|---|---|
| `GET /public/openapi/public.json` | Documento externo limitado a los endpoints con `PublicIntegration` |
| `GET /api/v1/identity/integration` | `Authorization: Bearer sk_…` con `identity.integration.read` |
| `/mcp` · `get_integration_identity` | HTTPS, API key o token OAuth para el recurso MCP. Exige `identity.integration.read` y en OAuth también `mcp:read`. |
| `GET` y `POST /api/v1/identity/api-keys`, `DELETE /api/v1/identity/api-keys/{id}` | Sesión con `identity.apikeys.manage` en `/settings/api-keys` |
| `GET /api/v1/identity/consent/{ticket}`, `POST /api/v1/identity/consent` | Sesión con `identity.connections.manage` en `/oauth/consent` |
| `GET /api/v1/identity/connections`, `DELETE /api/v1/identity/connections/{id}` | Misma política y titular de la conexión en `/settings/connections` |
| `/.well-known/oauth-protected-resource/mcp`, `/.well-known/oauth-authorization-server` | Descubrimiento del recurso y el emisor |
| `/connect/authorize`, `/connect/token`, `/connect/revocation` | Protocolo OAuth. La autorización y el canje requieren `resource` igual a la URL absoluta de `/mcp`. |

Los scopes `mcp:write` y `mcp:send` están reservados para fases posteriores. Por sí solos no habilitan la consulta. El consentimiento usa un ticket opaco protegido en Redis, una cookie Secure de navegador y una continuación de un solo uso. Caducan a los cinco minutos. El usuario y tenant esperados protegen contra cambios de sesión entre el renderizado y la decisión. La identidad autorizada se obtiene de la sesión.

## Despliegue

1. Aplica con MigrationService, en orden, `AddApiKeys`, `AddApiRequestLog`, `AddOAuthInfrastructure` y `AddMcpTasks`. Comprueba la conectividad a PostgreSQL y Redis y arranca Api y Worker con la misma base y las claves de Data Protection compartidas.
2. En desarrollo compila la SPA con `npm run build` en `src/Web` antes de iniciar Aspire. Usa `https://localhost:7450` para OAuth. El Compose local conserva la SPA en el puerto 8180 y ofrece `https://localhost:8443` en loopback con TLS autofirmado. Las claves OAuth locales son efímeras. Reiniciar la API invalida los tokens locales.
3. En producción configura `PUBLIC_BASE_URL` y `OAUTH_ISSUER` con el origen HTTPS de la aplicación, `OAUTH_LOCAL_COMPOSE=false` y `FORWARDED_HEADERS_KNOWN_NETWORKS` con los CIDR de los proxies de confianza. El proxy termina TLS, conserva el host externo y reenvía el esquema y la IP. Restringe el acceso directo al puerto HTTP interno.
4. Inyecta dos PFX con clave privada en base64 mediante `OAUTH_SIGNING_CERTIFICATE` y `OAUTH_ENCRYPTION_CERTIFICATE`. Usa `OAUTH_SIGNING_PASSWORD` y `OAUTH_ENCRYPTION_PASSWORD` para sus contraseñas. Todas las réplicas deben compartir certificados estables. Protege las copias de seguridad y los secretos fuera del repositorio.
5. Verifica descubrimiento, emisor, recurso y redirección exacta. Autoriza una conexión de prueba, consulta la identidad, revócala y verifica el rechazo. Controla los contadores de rechazo y errores OAuth, la latencia, los lotes de auditoría y la cola del Worker.

| Parámetro de la API | Valor por defecto |
|---|---|
| `RateLimiting:Api:PermitLimit` | 120 por minuto y credencial |
| `RateLimiting:Mcp:PermitLimit` | 60 por minuto y credencial |
| `RateLimiting:Cimd:PermitLimit` | 10 por minuto e IP |
| `RateLimiting:Auth` | Política de autenticación compartida por IP |
| `Idempotency:Hours` | 24 horas para escrituras marcadas |

Los límites devuelven 429 con `Retry-After`. Los fallos de Redis en los controles obligatorios producen 503. La reserva de idempotencia incluye tenant, credencial, método, ruta y clave. Una repetición idéntica recupera la respuesta cifrada y una solicitud en curso o con contenido diferente recibe 409. En F2 esta ruta de escritura se ejercita solo en pruebas.

El Worker procesa hasta 100 eventos por lote o espera 250 ms. Los eventos incluyen operación, estado, duración, IP y correlación. La clave primaria evita duplicados al reintentar. El inicializador y el mantenimiento diario crean la partición de este mes y las de los tres siguientes, además de la partición de respaldo. El mantenimiento elimina tareas terminadas hace más de siete días.

## Revisión de cumplimiento y seguridad

| Área de revisión | Evidencia por caso de uso |
|---|---|
| Validación y respuestas | Los validadores de creación y consentimiento controlan permisos delegables, vencimiento, ticket y sesión esperada. Las consultas proyectan DTO y las operaciones de administración devuelven errores de dominio. |
| Permisos y aislamiento | Las claves se filtran por tenant y las conexiones también por usuario. Solo `PlatformQueries.KeyByPrefixAsync` busca claves antes de autenticar. La clave tiene 256 bits de aleatoriedad, hash SHA-256 con comparación en tiempo constante, prefijo público y respuesta de creación `no-store`. |
| Auditoría y persistencia | Los eventos de seguridad registran altas, decisiones, revocaciones y rechazos. Se excluye el hash de los cambios auditados. La gestión de autorizaciones y tokens se coordina mediante transacciones de OpenIddict y EF. El uso de la API tiene un outbox independiente. |
| Arquitectura y API | El host compone los módulos. REST y MCP comparten el handler de lectura. El documento público excluye las rutas administrativas. El contrato SPA se regenera con Orval. |
| MCP | El filtro del SDK aplica la política de cada herramienta. El propietario de la tarea se identifica por tenant y credencial. MRTR vincula la confirmación a la herramienta, los argumentos, el permiso y la identidad durante cinco minutos. |
| OAuth y CIMD | HTTPS, URL canónica, verificación de todas las IP resueltas y conexión a IP validada con TLS para el nombre original. Se excluyen redes privadas, direcciones reservadas y servicios de metadatos. Sin redirecciones ni proxy. JSON de hasta 64 KiB con plazo de tres segundos. Caché máxima de una hora sujeta a las directivas del documento. Se comprueban `client_id`, `redirect_uri`, método público, PKCE, `iss`, recurso y revocación. |
| UI y pruebas | La clave aparece solo en el diálogo de creación. La pantalla de consentimiento identifica dominio, cuenta, tenant y scopes. Vitest, Playwright y los proyectos de tests cubren permisos, navegación, selección, rechazo, aprobación y revocación. |

La revisión se limita al cambio de F2. La prueba del navegador usa metadatos CIMD controlados. Las pruebas de descarga usan respuestas HTTP simuladas. Para certificar un agente comercial hace falta probar su documento, redirección y flujo de renovación reales.

## Comprobaciones reproducibles

Desde la raíz, con Docker disponible y las dependencias instaladas, ejecuta en PowerShell los siguientes comandos.

```powershell
dotnet build Email.slnx -c Release
dotnet ef migrations has-pending-model-changes --project src/Core --startup-project src/MigrationService
Push-Location src/Web
npm run api:generate
npm run typecheck
npm run lint
npm run format:check
npm test
npm run build
npx playwright install chromium
Pop-Location
$env:E2E_OAUTH = '1'
dotnet test --solution Email.slnx -c Release
Remove-Item Env:E2E_OAUTH
dotnet list Email.slnx package --vulnerable --include-transitive
```

Para Playwright utiliza un Compose de pruebas aislado con Mailpit, base desechable y límites de autenticación de CI. En `src/Web` define `E2E_BASE_URL` y `MAILPIT_URL` con los puertos de ese entorno y ejecuta `npm run test:e2e`. Ejecuta también `npm audit`. El job E2E de la rama principal instala Chromium, prueba el Compose y ejecuta el flujo OAuth con el build de React.

## Resultado de la validación local

- ✅ Compilación de la solución sin advertencias ni errores. EF no reportó cambios de modelo pendientes. Wolverine y Orval reprodujeron los archivos generados.
- ✅ 178 pruebas de .NET en Release, con 88 unitarias, 17 de arquitectura y 73 de integración. Incluyen Chromium, Redis, PostgreSQL y el cliente del SDK de MCP.
- ✅ 48 pruebas Vitest y ocho flujos Playwright contra un Compose aislado con los binarios publicados de la rama. TypeScript, lint, Prettier y build correctos. Vite avisó sobre el tamaño del paquete principal.
- ✅ La consulta de identidad y el intento tras revocar la clave aparecieron en PostgreSQL con estados 200 y 401. Se verificó el descubrimiento HTTPS local.
- ✅ La revisión de dependencias de NuGet, incluidas las transitivas, y npm no reportó vulnerabilidades conocidas. La revisión de F2 llevó a excluir la gestión de integraciones de las sesiones de soporte y a restringir las cabeceras reenviadas a redes de confianza.
- La ejecución remota de GitHub Actions, CodeQL y una prueba con certificados de producción quedan fuera de la validación local.

---
name: security-audit
description: Auditoría de seguridad del código del proyecto (control de acceso e IDOR entre tenants, autenticación, inyección, XSS, SSRF, redirecciones, archivos, datos sensibles, mensajería, MCP, rate limiting, dependencias, contenedores y headers) con reporte por severidad. Úsala al cerrar un feature (desde slice-compliance), al revisar un PR o como auditoría completa antes de cada release.
---

# Auditoría de seguridad

## Cuándo usarla
- **Modo feature/diff**: sobre los archivos del slice o de `git diff --name-only main...HEAD`. Lo invoca `slice-compliance`.
- **Modo completo**: todo el repositorio antes de cada release.

## Reglas
1. Revisa cada área de la tabla sobre el alcance elegido. Lee el código; los greps solo señalan dónde mirar.
2. Reporta un hallazgo **solo** si puedes describir un escenario de explotación concreto y plausible (quién, qué envía, qué obtiene). Si no, descártalo.
3. Cada hallazgo: severidad (Crítica, Alta, Media, Baja), `archivo:línea`, escenario, corrección concreta.
4. Crítica/Alta bloquean el cierre del feature y el release. Corrige o pide decisión explícita al usuario.
5. No reportes estilo ni buenas prácticas sin impacto de seguridad.
6. En modo completo, ejecuta además el escaneo de dependencias y revisa Dockerfiles y configuración de despliegue.

## Áreas y qué buscar
| Área | Revisar | Pistas de búsqueda |
|---|---|---|
| Control de acceso / IDOR | Endpoints o tools sin permiso; acceso por id sin filtro de tenant; `IgnoreQueryFilters()` injustificado; `tenantId` aceptado desde el request; escalada de rol; suplantación sin auditoría | `IgnoreQueryFilters`, `AllowAnonymous`, `TenantId` en Request, `FromSql` |
| Autenticación | Cookies `HttpOnly`/`Secure`/`SameSite`; protección CSRF (Fetch Metadata, `CsrfProtectionMiddleware`) en endpoints con cookie que cambian estado; API keys guardadas con hash y comparadas con `CryptographicOperations.FixedTimeEquals`; OAuth con PKCE S256, validación de `iss` y `redirect_uri` con coincidencia exacta | `Cookie`, `ApiKey`, `==` sobre secretos, `redirect_uri` |
| Inyección | SQL interpolado en `FromSqlRaw`/`ExecuteSqlRaw` (usar `FromSql`/parámetros); motor de plantillas fuera de sandbox (acceso a miembros arbitrarios, includes de archivos); CRLF en headers de mensajes salientes (asunto, remitente, reply-to) | `FromSqlRaw`, `ExecuteSqlRaw`, `\r`, `\n`, `MemberAccessStrategy` |
| XSS | `dangerouslySetInnerHTML`; vista previa de HTML de usuario sin `<iframe sandbox>` (sin `allow-scripts` + `allow-same-origin` juntos); CSP ausente o con `unsafe-inline` en scripts | `dangerouslySetInnerHTML`, `srcDoc`, `iframe`, `Content-Security-Policy` |
| SSRF | Peticiones a URLs controladas por el usuario (documentos CIMD, imágenes remotas, webhooks): exigir HTTPS, resolver DNS y bloquear IPs privadas, loopback, link-local y metadata cloud (169.254.169.254), timeout corto, límite de tamaño, sin seguir redirecciones a destinos no validados | `HttpClient`, `GetAsync(url`, `client_id` como URL |
| Redirección abierta | `returnUrl` de login y `redirect_uri` de OAuth deben ser locales o de lista blanca (`Url.IsLocalUrl`) | `returnUrl`, `Redirect(` |
| Archivos | Límite de tamaño y tipo validado por contenido; nombres de storage generados (sin path traversal `..`); inyección CSV en exportaciones (escapar celdas que empiezan con `= + - @`) | `IFormFile`, `Path.Combine`, `.csv` |
| Datos sensibles | Secretos en código o `appsettings*.json`; PII, tokens o API keys en logs, trazas, auditoría o mensajes de error; ProblemDetails con stack traces | `password`, `secret`, `token`, `LogInformation(` con datos de usuario |
| Asignación masiva | Bindear entidades directamente desde el request o mapear todas las propiedades sin lista explícita | Entidades como parámetro de endpoint |
| Mensajería | Mensajes externos (colas, notificaciones de proveedores) sin validar origen/firma; handlers no idempotentes ante duplicados | Handlers de eventos externos |
| MCP | Contenido de terceros devuelto por tools tratado como instrucción (prompt injection); **token passthrough** (reenviar el token del cliente a otros servicios); tools destructivas sin confirmación MRTR; scopes más amplios de lo necesario; datos de otro tenant | `Modules/*/Mcp/*Tools.cs` |
| Abuso | Rate limiting en login, API pública, MCP y operaciones costosas; bloqueo tras intentos fallidos | `RequireRateLimiting`, `Lockout` |
| Dependencias | Paquetes con vulnerabilidades conocidas | `dotnet list package --vulnerable --include-transitive`; `npm audit --omit=dev` (en `src/Web`) |
| Contenedores y headers | Imágenes ejecutan como usuario no root; headers `Strict-Transport-Security`, `X-Content-Type-Options: nosniff`, `Referrer-Policy`, `frame-ancestors` en CSP | `Dockerfile`, `USER`, middleware de headers |

## Formato del reporte
```
Alcance: feature Projects/ArchiveProject (6 archivos) | modo: feature
| Sev.  | Ubicación                         | Escenario                                                             | Corrección |
| Alta  | Modules/Projects/ExportProjects.cs:58 | Un usuario crea un proyecto llamado "=HYPERLINK(...)"; al exportar, la celda ejecuta la fórmula en la hoja del administrador | Prefijar con ' las celdas que empiezan con = + - @ |
| Media | Api/Program.cs:40                 | Sin rate limit en /api/v1/auth/login: fuerza bruta de contraseñas     | .RequireRateLimiting("login") + lockout de Identity |
Descartados: 2 (sin escenario explotable)
Dependencias: sin vulnerabilidades conocidas
```

## Prohibido
- Reportar hallazgos genéricos sin escenario concreto.
- Ocultar o rebajar severidad para cerrar un feature.
- Corregir una vulnerabilidad desactivando la funcionalidad de seguridad del framework.
- Pegar secretos encontrados en el reporte (indica solo archivo:línea).

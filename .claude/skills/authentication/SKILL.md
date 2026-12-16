---
name: authentication
description: Autenticación con ASP.NET Core Identity (cookies para la SPA), API keys para integraciones y OpenIddict como servidor OAuth 2.1 (PKCE, iss, CIMD) para clientes MCP. Úsala al tocar login, sesiones, API keys, tokens o el flujo OAuth.
---

# Autenticación

## Cuándo usarla
- Login, logout, registro, recuperación de contraseña, MFA.
- Crear, rotar o validar API keys.
- Configurar o extender OpenIddict (flujo authorization code, CIMD, consentimiento).

## Reglas
1. **Tres esquemas**, seleccionados por policy scheme según la petición:
   - Cookie de Identity → SPA (mismo origen). `HttpOnly`, `Secure`, `SameSite=Lax`, expiración deslizante.
   - API key → header `Authorization: Bearer <key>` con prefijo reconocible (`sk_...`); para integraciones y agentes.
   - Token OpenIddict (validación local) → clientes OAuth (MCP).
2. Usuario global (Identity); la pertenencia a tenants es una **membresía** con rol. Con una sola membresía activa el login entra directo; con varias, la SPA pide elegir (`/select-tenant`). `PUT /api/v1/identity/session/tenant` verifica la membresía y reemite la cookie con claims `tenant_id` y `permission` (ver `authorization`).
3. Identity **sin `IdentityDbContext`**: `AppDbContext` no depende de los módulos. El módulo Identity mapea sus tablas con `IEntityTypeConfiguration` y registra `AddIdentityCore<User>` + `UserOnlyStore<User, AppDbContext, Guid>` con `AutoSaveChanges = false` (guarda el handler con el outbox). Un handler hace **una sola** operación de `UserManager` que actualice al usuario: dos seguidas rompen el `ConcurrencyStamp`.
4. **Primer SuperAdmin** por `/setup`, con un código de un solo uso: el MigrationService lo genera mientras no exista un SuperAdmin, guarda solo su hash (24 h) y lo escribe una vez en su log. Tras usarse, `/setup` queda cerrado (409).
5. Claves de **Data Protection** en PostgreSQL (`PersistKeysToDbContext`), compartidas por Api y Worker. El MigrationService usa claves en memoria (`AddPersistence(persistDataProtectionKeys: false)`).
6. Los tokens de los enlaces de correo (invitación, restablecer contraseña) viajan en el **fragmento** (`#token=...`), que el navegador no envía al servidor ni a los logs. La SPA los manda en el cuerpo de un POST.
7. API keys: se muestran una sola vez; en BD solo el **hash** (SHA-256) + prefijo para identificarla. Comparación en tiempo constante. Pertenecen a un tenant, tienen permisos propios, expiración opcional y se pueden revocar.
8. OpenIddict sobre el mismo `AppDbContext`: authorization code + `RequireProofKeyForCodeExchange()`, endpoints con passthrough para que la SPA muestre login, selección de tenant y consentimiento. Scopes: `mcp:read`, `mcp:write`, `mcp:send`.
9. CIMD (client_id = URL de metadatos): se resuelve en un handler propio de OpenIddict que descarga el documento con protección SSRF (solo https, sin IPs privadas/metadata, timeout y tamaño máximo), lo cachea y valida `redirect_uris` exactas. No implementar DCR salvo decisión explícita.
10. **CSRF** con Fetch Metadata (`CsrfProtectionMiddleware`): toda petición que cambia estado con `Sec-Fetch-Site` distinto de `same-origin`/`none`, o con un `Origin` de otro host, recibe 403 (`common.csrf_rejected`). Los clientes que no son navegador no envían esos headers y pasan. Reemplaza al token antiforgery; la protección automática anunciada para .NET 11 no está en el SDK 11.0.101.
11. Rate limiting (policy `RateLimitPolicies.Auth`, por IP, `RateLimiting:Auth:PermitLimit`) en login, setup, recuperación y restablecimiento de contraseña, consulta y aceptación de invitaciones y endpoint de token. Lockout de Identity: 5 intentos, 15 min.
12. Cabeceras de seguridad en todas las respuestas (`SecurityHeadersMiddleware`): CSP sin `unsafe-inline` en scripts, `nosniff`, `Referrer-Policy`, `Permissions-Policy`, `X-Frame-Options: DENY` y HSTS fuera de Development.
13. Todo evento de autenticación se audita como evento de seguridad (ver `auditing`). `ForgotPassword` responde siempre 202: no revela si el correo existe.

## Integraciones de F2

Solo Admin gestiona las claves del tenant, que sobreviven a la salida del creador. Cada miembro gestiona sus conexiones OAuth personales. El recurso OAuth es `{origen}/mcp`. Exige PKCE S256 y consentimiento explícito con ticket y cookie de cinco minutos. El token de acceso dura 15 minutos. La renovación requiere `offline_access`, rota en cada uso y termina a los 30 días del consentimiento. Verifica `OAuthAccess` tanto en el intercambio como al autenticar cada llamada.

## Ejemplo
```csharp
services.AddOpenIddict()
    .AddCore(o => o.UseEntityFrameworkCore().UseDbContext<AppDbContext>())
    .AddServer(o =>
    {
        o.SetAuthorizationEndpointUris("/connect/authorize").SetTokenEndpointUris("/connect/token");
        o.AllowAuthorizationCodeFlow().AllowRefreshTokenFlow();
        o.RequireProofKeyForCodeExchange();
        o.RegisterScopes("mcp:read", "mcp:write", "mcp:send");
        o.UseAspNetCore().EnableAuthorizationEndpointPassthrough();
    })
    .AddValidation(o => { o.UseLocalServer(); o.UseAspNetCore(); });
```

## Prohibido
- Guardar API keys, tokens o secretos en texto plano o en logs.
- JWT propios emitidos a mano.
- Tokens en `localStorage` en la SPA (la SPA usa solo la cookie).
- Reenviar el token recibido a servicios externos (token passthrough).
- Certificados de desarrollo de OpenIddict fuera de Development.

## Verificación
- Tests: login válido/ inválido (auditado), bloqueo tras 5 fallos, 429 del rate limit, POST cross-site → 403, setup con código válido/ inválido/ repetido, API key revocada → 401, cambio de tenant sin membresía → 403, flujo OAuth con PKCE.
- `security-audit` sobre cualquier cambio en esta área.

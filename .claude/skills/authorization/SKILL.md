---
name: authorization
description: Autorización por permisos (constantes por módulo, roles fijos Admin/Editor/Viewer, SuperAdmin de plataforma, RequirePermission, policies dinámicas, scopes OAuth). Úsala al proteger endpoints, tools MCP o acciones de UI.
---

# Autorización por permisos

## Cuándo usarla
- Crear un endpoint, tool MCP o pantalla que requiera control de acceso.
- Agregar un permiso nuevo o cambiar qué rol lo tiene.

## Permisos de integración

`identity.apikeys.manage` corresponde a Admin. `identity.connections.manage` e `identity.integration.read` corresponden a Admin, Editor y Viewer.

Los permisos que se pueden dar a integraciones están en `PermissionDelegation` (módulo Identity): un mapa permiso → scope (`mcp:read` para lecturas, `mcp:write` para crear y editar, `mcp:send` para acciones masivas). Una API key recibe los permisos elegidos que tenga quien la crea; una conexión OAuth, los permisos de su rol cuyo scope se concedió. Si el consentimiento no deja ningún permiso, la autorización se rechaza (`access_denied`). Un permiso nuevo para integraciones se agrega a ese mapa y a la lista de la UI (`integrationPermissions`); los de administración (miembros, claves) nunca se delegan.

## Reglas
1. El código autoriza **siempre por permiso**, nunca por rol.
2. Permisos como constantes en `Modules/<M>/Contracts/<Module>Permissions.cs` con formato `"<module>.<acción>"` o `"<module>.<recurso>.<acción>"` (`projects.read`, `identity.members.invite`). Los de plataforma empiezan con `platform.` (`platform.tenants.create`).
3. Roles fijos de tenant (Admin, Editor, Viewer) se mapean a permisos en `Core.Modules.Identity.RolePermissions` (vive en Identity porque usa los `Contracts` de cada módulo; Infrastructure no puede depender de módulos). Agregar un permiso implica asignarlo a los roles en ese mapa.
4. Rol de plataforma `SuperAdmin` (`User.PlatformRole`, no un rol de Identity): gestiona tenants y planes; **no** tiene permisos de tenant salvo en suplantación, donde recibe los de Admin del tenant (ver `multitenancy`).
5. Claims (`AppClaimTypes`): `tenant_id`, un `permission` por permiso efectivo, `impersonator_id` e `impersonation_expires_at` si hay suplantación. `SecurityStampValidator` revalida la cookie **cada minuto** y recalcula tenant y permisos: cambiar el rol o quitar una membresía actualiza el security stamp, y el cambio aplica en menos de 1 min. La suplantación vencida se corta en cada petición.
6. Endpoints: `.RequirePermission(<Module>Permissions.X)`; sin autenticación solo con `.AllowAnonymous()` explícito.
7. Tools MCP: `[Authorize(Policy = <Module>Permissions.X)]`. Permisos efectivos = permisos del usuario ∩ scopes otorgados (`mcp:read` lectura, `mcp:write` crear/editar, `mcp:send` acciones de alto impacto).
8. API keys: permisos propios ⊆ permisos del creador.
9. Policies dinámicas: el `IAuthorizationPolicyProvider` crea una policy por nombre de permiso que exige el claim `permission`.
10. Autorización de recurso (¿este objeto es del tenant?) la garantiza el filtro de tenant; reglas extra (dueño del recurso) en el handler con `Result` Forbidden.
11. Frontend: `requirePermission(context, Permissions.X)` en `beforeLoad`, `usePermission`/`<Can>` para acciones y `permission` en cada entrada de `navigation.ts` (`src/lib/permissions.ts` refleja los códigos del backend). Es solo UI: la seguridad la impone siempre el backend.

## Ejemplo
```csharp
public static class ProjectsPermissions
{
    public const string Read = "projects.read";
    public const string Create = "projects.create";
    public const string Archive = "projects.archive";
}

// RolePermissions
[TenantRole.Editor] = [ProjectsPermissions.Read, ProjectsPermissions.Create],
[TenantRole.Admin]  = [ProjectsPermissions.Read, ProjectsPermissions.Create, ProjectsPermissions.Archive],

// Endpoint
.RequirePermission(ProjectsPermissions.Archive);
```

## Prohibido
- `[Authorize(Roles = "...")]` o `User.IsInRole(...)` en código de negocio.
- Strings de permiso literales fuera de `<Module>Permissions`.
- Endpoints o tools sin declaración de autorización.
- Confiar en que la UI oculte acciones como control de acceso.

## Verificación
- Tests de arquitectura (`SecurityRulesTests`): sin `IsInRole`/`RequireRole` ni `[Authorize(Roles)]`; permisos solo en `<Module>Permissions` de `Contracts/` con el formato de la regla 2.
- Test de convención: todo endpoint/tool declara permiso o `AllowAnonymous`.
- Integración: matriz de permisos por rol (`PermissionMatrixTests`) y permisos frescos tras cambiar el rol.
- Integración: 403 para un rol sin el permiso; 403 para token OAuth sin el scope.

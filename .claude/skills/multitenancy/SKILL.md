---
name: multitenancy
description: Multi-tenancy con base de datos compartida (ITenantOwned, ITenantContext, filtro global EF Core, interceptor, propagación a mensajes, suplantación de SuperAdmin). Úsala al crear entidades, consultas, mensajes o funciones de plataforma.
---

# Multi-tenancy (BD compartida)

## Cuándo usarla
- Crear una entidad de datos de tenant o una de plataforma.
- Escribir handlers de mensajes, jobs o consultas fuera de una petición HTTP.
- Funciones de SuperAdmin o suplantación.

## Reglas
1. Toda entidad de datos de tenant implementa `ITenantOwned`. Entidades de plataforma (tenants, planes, usuarios globales) no.
2. `ITenantContext` es la única fuente del tenant actual. En HTTP sale del claim `tenant_id` (cookie, token) o de la API key; en mensajes, del `TenantId` del envelope de Wolverine, que restablece el middleware global `TenantContextMiddleware`. Fuera de una petición (jobs, handlers de plataforma) se fija con `ITenantContextSetter.Set(...)`; ambas interfaces son la misma instancia por scope.
3. `AppDbContext` aplica un filtro global **con nombre** (`AppDbContext.TenantFilter = "Tenant"`) `e.TenantId == tenantContext.TenantId` a todo `ITenantOwned`. El interceptor `TenantInterceptor` asigna `TenantId` al insertar y **rechaza** modificar entidades de otro tenant.
4. Sin tenant en contexto, las consultas a `ITenantOwned` no devuelven nada (falla cerrado).
5. Un recurso de otro tenant responde **404**, nunca 403 (no revelar existencia).
6. Al publicar mensajes, el outbox (`IDbContextOutbox<AppDbContext>`, registrado por `MessagingExtensions`) pone en el envelope el `TenantId` del contexto actual. Para otro tenant: `new DeliveryOptions { TenantId = tenantId.ToString() }`.
7. Jobs de plataforma que recorren todos los tenants iteran explícitamente y establecen el contexto por tenant; nunca desactivan el filtro global.
8. Lecturas entre tenants solo en la **lista permitida** de funciones de plataforma, que vigila `SecurityRulesTests.IgnoreQueryFilters_IsOnlyUsedByTheAllowList`. Hoy: `Core.Modules.Identity.PlatformQueries` (membresías del usuario para el selector de tenant, invitación por token, conteo de Admins y búsqueda de una API key por prefijo antes de autenticar). Omiten solo el filtro de tenant: `IgnoreQueryFilters([AppDbContext.TenantFilter])`.
9. **Suplantación** (`POST/DELETE /api/v1/identity/impersonation`, permiso `platform.tenants.impersonate`): solo SuperAdmin; motivo de 10 a 500 caracteres, de 5 a 60 minutos; agrega claims `tenant_id` + `impersonator_id` + `impersonation_expires_at` y da los permisos de Admin del tenant. La UI muestra un banner y todo queda auditado con `ImpersonatorId`.
10. Claves de caché, grupos de SignalR y rutas de archivos incluyen el tenantId.
11. Índices de tablas de tenant empiezan por `tenant_id`.

## Ejemplo
```csharp
// AppDbContext.OnModelCreating
foreach (var type in modelBuilder.Model.GetEntityTypes()
             .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType)))
{
    modelBuilder.Entity(type.ClrType).HasQueryFilter(
        BuildTenantFilter(type.ClrType)); // e => ((ITenantOwned)e).TenantId == _tenant.TenantId
}

// Test de aislamiento (integración)
var projectId = await CreateProjectAs(tenantA);
var response = await ClientFor(tenantB).GetAsync($"/api/v1/projects/{projectId}");
response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
```

## Prohibido
- Recibir `tenantId` en el body o query de un request de tenant (siempre del contexto).
- `IgnoreQueryFilters()` fuera de código de plataforma auditado.
- SQL manual sin `WHERE tenant_id = @tenantId`.
- Caché, archivos o eventos sin tenantId.

## Verificación
- Cada endpoint de lectura/escritura tiene test de aislamiento entre dos tenants.
- Test de convención (`SecurityRulesTests`): toda entidad `ITenantOwned` tiene el filtro `Tenant`; `IgnoreQueryFilters` solo en la lista permitida.
- Integración: el handler del Worker ve el tenant del envelope (`Invite_PublishesTheEmailWithTheTenantInTheEnvelope`).

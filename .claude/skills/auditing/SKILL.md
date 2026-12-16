---
name: auditing
description: Los cuatro tipos de auditoría (cambios de entidades, eventos de seguridad, acciones de negocio y uso de API/MCP) con IAuditLog, interceptores y tablas particionadas. Úsala al crear casos de uso, flujos de seguridad o endpoints públicos.
---

# Auditoría

## Cuándo usarla
- Todo caso de uso que cambia datos o ejecuta una acción relevante.
- Flujos de autenticación, permisos, API keys o suplantación.
- Endpoints de API pública o tools MCP.

## Uso de integraciones

`UsageMiddleware` publica `RecordApiRequest` mediante un outbox independiente. `RecordApiRequestHandler` procesa lotes en el Worker e inserta por identificador y fecha en `api_request_log`. Registra la operación MCP en `HttpContext.Items["mcp.operation"]`. Omite argumentos, cuerpos, cabeceras y tokens. `AuditPartitions` mantiene las particiones mensuales de ambas tablas.

## Reglas
1. **Cambios de entidades**: automáticos para entidades `IAuditable` vía `AuditTrailInterceptor` (acción `entity.<entidad>.created|updated|deleted`, valores antes/después en JSON). Marca campos sensibles con `[AuditIgnore]` (hashes de tokens, códigos) para excluirlos. `User` no es `IAuditable`: sus cambios se auditan como eventos de seguridad.
2. **Acciones de negocio**: explícitas en el handler con `audit.RecordBusiness("<module>.<entity>.<verbo>", nameof(Entity), id, data)`.
3. **Eventos de seguridad**: `audit.RecordSecurity("security.<área>.<verbo>", data, userId?, tenantId?)` (los dos últimos cuando aún no hay sesión, p. ej. login fallido): login ok/fallido/bloqueado, logout, setup, contraseña (solicitud, restablecimiento, cambio), cambio de tenant, cambio de rol o membresía, invitaciones, creación/revocación de API key, inicio/fin de suplantación.
4. **Uso de API pública y MCP**: middleware que registra endpoint/tool, resultado, IP y duración; se encola en lote vía Wolverine a la tabla particionada `api_request_log`.
5. Todo registro incluye `TenantId`, `UserId`, `ImpersonatorId`, `CorrelationId` (trace id de OpenTelemetry), IP y fecha; los completa `IAuditLog` desde `ITenantContext`.
6. Auditoría de negocio, seguridad y cambios se guarda en la **misma transacción** (`IDbContextOutbox<AppDbContext>.SaveChangesAndFlushMessagesAsync` del handler, ver `use-cases`).
7. Operaciones masivas (`ExecuteUpdateAsync`/`ExecuteDeleteAsync`) no pasan por el interceptor: registra una acción de negocio con el alcance.
8. Los registros de auditoría son de solo inserción; nadie los edita ni borra salvo la retención por particiones.
9. `data` contiene IDs y valores no sensibles; nunca contraseñas, tokens, API keys ni contenido personal completo.
10. Tabla `audit_entries` **particionada por mes** (`PARTITION BY RANGE (occurred_at)`, PK `(id, occurred_at)`, partición `DEFAULT` de respaldo), creada con SQL en la migración y fuera del modelo de migraciones (`ExcludeFromMigrations`). `AuditPartitions.EnsureAsync` crea el mes actual y los 3 siguientes: lo corren el MigrationService (`IDatabaseInitializer`) y el mensaje recurrente diario `DailyMaintenance` del Worker. La retención con `DROP` de particiones llega en F8.

## Ejemplo
```csharp
[WolverineIgnore]
internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
{
    public async Task<Result> Handle(Request request, CancellationToken ct)
    {
        // ... cambiar entidad
        audit.RecordBusiness("projects.project.archived", nameof(Project), project.Id,
            new { request.Reason });
        await outbox.SaveChangesAndFlushMessagesAsync(ct); // persiste cambios + auditoría + outbox
        return Result.Success();
    }
}

audit.RecordSecurity("security.apikey.revoked", new { apiKeyId, prefix });
```

## Prohibido
- Registrar auditoría con `ILogger` (logs no son auditoría).
- Guardar secretos o datos personales completos en `data`.
- Auditar en una transacción separada de la operación.
- Endpoints de edición o borrado de auditoría.

## Verificación
- El caso de uso relevante registra su acción de negocio (test de integración consulta la tabla).
- Los eventos de seguridad del flujo están cubiertos por tests.

---
name: caching
description: Caché con HybridCache (memoria L1 + Redis L2), claves por tenant, tags e invalidación. Úsala al cachear lecturas costosas o datos de referencia.
---

# Caché (HybridCache + Redis)

## Cuándo usarla
- Una lectura frecuente y costosa con datos que cambian poco (configuración, catálogos, permisos resueltos).
- Hay un cuello de botella medido; no caches por defecto.

## Datos de integraciones

`AddPlatformCache` configura HybridCache en Api y Worker. El documento público CIMD es global, se identifica por el hash de su URL y caduca en una hora como máximo. Los límites por credencial, la idempotencia y MRTR incluyen el tenant y la credencial. Usa las operaciones atómicas de Redis para reservas y consumo único.

## Reglas
1. Usa solo `HybridCache` (inyectado). Redis es el L2 configurado por Aspire (`redis`).
2. Clave: `"<module>:<entity>:<tenantId>:<id>"`. **Toda clave de datos de tenant incluye el tenantId**.
3. Tags para invalidar en grupo: `"<module>:<tenantId>"`, `"<module>:<entity>:<id>"`.
4. Invalida en el mismo handler que modifica el dato, después de `SaveChangesAsync`: `RemoveAsync(key)` o `RemoveByTagAsync(tag)`.
5. Expiración explícita (`HybridCacheEntryOptions.Expiration`); por defecto corta (≤ 10 min).
6. Cachea DTOs serializables (records), nunca entidades EF ni objetos con referencias a DbContext.
6b. Excepción: un objeto inmutable que no se puede serializar (por ejemplo, un árbol ya parseado) se cachea solo en memoria con `HybridCacheEntryFlags.DisableDistributedCache`. El tipo es `sealed` y lleva `[ImmutableObject(true)]` para que HybridCache reutilice la instancia; verifica que lo haga con un test. Comprueba antes de leer la caché que la fuente siga siendo válida (existe y pertenece al tenant) y no caches resultados vacíos.
7. Redis también se usa para rate limiting distribuido, claves de idempotencia y backplane de SignalR; no lo uses como base de datos.
8. Pasa el `CancellationToken` a `GetOrCreateAsync`.

## Ejemplo
```csharp
internal sealed class Handler(AppDbContext db, HybridCache cache, ITenantContext tenant)
{
    public async Task<Result<Response>> Handle(Request request, CancellationToken ct)
    {
        var key = $"projects:project:{tenant.TenantId}:{request.Id}";
        var dto = await cache.GetOrCreateAsync(
            key,
            async token => await db.Set<Project>().AsNoTracking()
                .Where(p => p.Id == request.Id)
                .Select(p => new Response(p.Id, p.Name))
                .FirstOrDefaultAsync(token),
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromMinutes(5) },
            tags: [$"projects:{tenant.TenantId}"],
            cancellationToken: ct);

        return dto is null ? ProjectErrors.NotFound : dto;
    }
}
```

## Prohibido
- `IMemoryCache`/`IDistributedCache` directo en código de negocio.
- Claves sin tenantId para datos de un tenant.
- Cachear datos sensibles (tokens, secretos) o respuestas autorizadas por usuario sin incluir el usuario en la clave.
- Cachear sin estrategia de invalidación.

## Verificación
- Test que modifica el dato y comprueba que la lectura siguiente refleja el cambio.

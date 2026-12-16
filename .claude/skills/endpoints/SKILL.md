---
name: endpoints
description: Reglas para definir endpoints HTTP con Minimal APIs (rutas /api/v1, TypedResults, permisos, validación, OpenAPI). Úsala al crear o modificar cualquier endpoint de la Api.
---

# Endpoints (Minimal APIs)

## Cuándo usarla
- Exponer un caso de uso por HTTP.
- Cambiar ruta, respuesta, permisos o metadatos OpenAPI de un endpoint.

## API de integraciones

Marca los endpoints públicos con `.WithMetadata(new PublicIntegration())` y su permiso. El documento `/public/openapi/public.json` solo los incluye a ellos. Para escrituras usa `new PublicIntegration(RequiresIdempotency: true)` y prueba `Idempotency-Key`, conflicto de cuerpo y repetición. Los endpoints privados conservan la sesión por cookie.

## Reglas
1. El endpoint se define en el método `Map(RouteGroupBuilder group)` del archivo del caso de uso (ver `use-cases`).
2. El grupo del módulo es `/api/v1/<module-kebab>` y se crea en `<Module>Module.MapEndpoints`.
3. El lambda solo: recibe Request + Handler + `CancellationToken`, llama al handler y devuelve `result.ToHttpResult(...)`. Sin lógica.
4. Siempre `TypedResults` (Ok, Created, NoContent). Respuestas de error: ProblemDetails vía `ToHttpResult`, que devuelve `Results<TSuccess, ProblemHttpResult>` (la respuesta de éxito queda en OpenAPI). Declara los errores esperados con `.ProducesProblem(StatusCodes.Status404NotFound)`; los 400 de validación los declara `WithValidation`.
5. Toda ruta declara `.RequirePermission(<Module>Permissions.X)` o `.AllowAnonymous()` explícito (ver `authorization`).
6. Todo endpoint con body declara `.WithValidation<Request>()` (ver `validation`).
7. Metadatos obligatorios: `.WithName(nameof(UseCase))` (único, se usa como operationId en Orval) y `.WithSummary("...")` en español.
8. Verbos: GET leer, POST crear/acción, PUT reemplazar, PATCH parcial, DELETE borrar. Acciones de dominio como subrecurso: `POST /{id}/archive`.
9. IDs en ruta con restricción `{id:guid}`. Query params con `[AsParameters] Request` y `[FromQuery(Name = "camelCase")]` en cada parámetro del record, para que el contrato use camelCase.
9b. Los nombres de esquema OpenAPI se derivan del tipo anidado (`CreateNote.Request` → `CreateNoteRequest`): no los renombres a mano.
10. Endpoints públicos que crean efectos (API key) aceptan header `Idempotency-Key`.
11. Rate limiting con políticas nombradas (`.RequireRateLimiting("api-key")`) en endpoints de API pública.

## Ejemplo
```csharp
internal static void Map(RouteGroupBuilder group) =>
    group.MapPost("/{id:guid}/archive",
            async (Guid id, Handler handler, CancellationToken ct) =>
                (await handler.Handle(new Request(id), ct)).ToHttpResult(() => TypedResults.NoContent()))
        .WithName(nameof(ArchiveProject))
        .WithSummary("Archiva un proyecto")
        .RequirePermission(ProjectsPermissions.Archive);
```

## Prohibido
- Controllers, `[ApiController]` o librerías de endpoints de terceros.
- Acceder a `AppDbContext` directamente desde el lambda.
- `Results.Ok(...)` sin tipar, o devolver entidades (siempre un `Response` record).
- Rutas sin versión `/api/...` o fuera del grupo del módulo.
- `try/catch` en el endpoint para errores de negocio (usar `Result`).

## Verificación
- Test de convención: todo endpoint tiene permiso o `AllowAnonymous`.
- Integración: 2xx feliz, 400 validación, 403 sin permiso, 404 otro tenant.

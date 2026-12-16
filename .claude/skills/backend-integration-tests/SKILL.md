---
name: backend-integration-tests
description: Tests de integración con WebApplicationFactory, PostgreSQL en Testcontainers, Respawn, usuarios por tenant y tracked sessions de Wolverine. Úsala al probar endpoints, aislamiento de tenants, permisos, mensajería o tools MCP.
---

# Tests de integración (backend)

## Cuándo usarla
- Todo endpoint nuevo o modificado.
- Aislamiento entre tenants, permisos, auditoría, handlers de mensajes y tools MCP.

## Pruebas de integraciones

`ApiFactory` usa PostgreSQL y Redis de Testcontainers. Mantén aislados los contadores y tickets entre pruebas. Usa `McpClient` con transporte Streamable HTTP y registra las herramientas de prueba solo en la fábrica derivada, como en `McpHarnessTests`.

## Reglas
1. Proyecto `tests/IntegrationTests`. Una fixture compartida (`[assembly: AssemblyFixture]` de xUnit v3) levanta **un** contenedor PostgreSQL (Testcontainers, misma versión mayor que producción) y aplica migraciones.
2. `WebApplicationFactory<Program>` sustituye la cadena de conexión por la del contenedor y los servicios externos por fakes (proveedores de terceros, `IFileStorage` local, `TimeProvider` fake).
3. Antes de cada test, `Respawner.ResetAsync` limpia los datos (excluye tablas de migraciones y semillas).
4. Helpers para crear clientes autenticados: `ClientFor(tenant, role)` y `ClientWithApiKey(tenant, permissions)`.
5. **Matriz mínima por endpoint**: éxito (2xx), validación (400 con el campo), sin permiso (403), recurso de otro tenant (404).
6. Verifica efectos en BD con un `AppDbContext` nuevo (no el de la petición) y la auditoría registrada.
7. Mensajería: `host.InvokeMessageAndWaitAsync(msg)` o `TrackActivity()` para esperar cascadas y afirmar mensajes enviados.
8. MCP: `McpClient` del SDK contra el servidor de prueba; comprueba tools visibles por scope y la confirmación de las destructivas.
9. Tests independientes, sin datos compartidos entre tests. Como comparten la base y Respawn la limpia antes de cada test, no corren en paralelo (`parallelizeTestCollections: false` en `xunit.runner.json`).
11. `ApiFactory` (fixture de assembly) arranca PostgreSQL, fija la cadena por variable de entorno **antes** de construir el host (Program.cs la lee al registrar servicios), aplica las migraciones y configura Wolverine en modo solo, provisionando su almacenamiento (`AddResourceSetupOnStartup`) y escuchando la cola `worker`. Así el test ve el viaje completo Api → outbox → cola → handler.
12. En tracked sessions usa `.IncludeExternalTransports()` y busca el mensaje propio con `MessagesOf<T>()`: la cola puede traer mensajes de tests anteriores.
13. `FakeTimeProvider` solo avanza (no se puede retroceder): compara contra `Clock.GetUtcNow()`.
10. Aserciones con Shouldly.

## Ejemplo
```csharp
public sealed class ArchiveProjectTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Archive_FromOtherTenant_ReturnsNotFound()
    {
        var projectId = await SeedProjectAsync(TenantA);

        var response = await ClientFor(TenantB, TenantRole.Admin)
            .PostAsync($"/api/v1/projects/{projectId}/archive", null, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Archive_AsViewer_ReturnsForbidden()
    {
        var projectId = await SeedProjectAsync(TenantA);

        var response = await ClientFor(TenantA, TenantRole.Viewer)
            .PostAsync($"/api/v1/projects/{projectId}/archive", null, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
```
```csharp
// Fixture: contenedor y Respawn
_postgres = new PostgreSqlBuilder("postgres:18.6").WithDatabase("appdb").Build(); // misma versión que el AppHost
await _postgres.StartAsync();
_respawner = await Respawner.CreateAsync(conn, new RespawnerOptions
    { DbAdapter = DbAdapter.Postgres, SchemasToInclude = ["public"] });
```

## Prohibido
- Base de datos en memoria o SQLite para simular PostgreSQL.
- Llamar a AWS u otros servicios reales.
- Un contenedor por test.
- Depender del orden de ejecución.

## Verificación
- `dotnet test tests/IntegrationTests` en verde con la matriz mínima por endpoint.

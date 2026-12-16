---
name: configuration
description: Configuración con Options pattern validado al arrancar, secretos fuera del código y TimeProvider. Úsala al agregar parámetros configurables, conexiones o secretos.
---

# Configuración y secretos

## Cuándo usarla
- Un valor que cambia por entorno (límites, URLs, credenciales, feature switches).
- Agregar un servicio externo que necesita configuración.

## Configuración de integraciones

Ver [F2](../../plan/fase-02-integraciones.md) para `OAuth:Issuer`, certificados de firma y cifrado, límites distribuidos e idempotencia. Usa un origen HTTPS público estable en producción. Inyecta los certificados y sus contraseñas mediante secretos del entorno.

## Reglas
1. Una clase `sealed class <Area>Options` por sección, con `const string SectionName`, propiedades `init` y DataAnnotations.
2. Registro: `services.AddOptions<T>().BindConfiguration(T.SectionName).ValidateDataAnnotations().ValidateOnStart()`. Validaciones complejas con `IValidateOptions<T>`.
3. Consume con `IOptions<T>` (fijo) o `IOptionsMonitor<T>` (recargable). Nunca `IConfiguration["..."]` en código de negocio.
4. Cadenas de conexión de recursos Aspire (`appdb`, `redis`) las inyecta Aspire por `WithReference`; no se escriben en appsettings.
5. Secretos: desarrollo con `dotnet user-secrets` o parámetros de Aspire (`AddParameter(..., secret: true)`); producción como variables de entorno en Dokploy. Nunca en `appsettings*.json` ni en el repositorio.
6. `appsettings.json` solo con valores no sensibles y por defecto seguros.
7. Hora siempre con `TimeProvider` inyectado (registrado como `TimeProvider.System`; en tests `FakeTimeProvider`).
8. Nombres de sección en PascalCase; variables de entorno con `__` (`Storage__BucketName`).

## Ejemplo
```csharp
public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    [Required] public string Provider { get; init; } = "Local";   // Local | S3
    public string? BucketName { get; init; }
    [Range(1, 500)] public int MaxUploadMb { get; init; } = 25;
}

services.AddOptions<StorageOptions>()
    .BindConfiguration(StorageOptions.SectionName)
    .ValidateDataAnnotations()
    .Validate(o => o.Provider != "S3" || !string.IsNullOrEmpty(o.BucketName), "BucketName es obligatorio con S3")
    .ValidateOnStart();
```

## Prohibido
- Secretos o contraseñas en código, appsettings o logs.
- `Environment.GetEnvironmentVariable` en código de negocio.
- `DateTime.Now`/`UtcNow`/`DateTimeOffset.UtcNow` directos.
- Opciones sin validación al arrancar.

## Verificación
- La app falla al arrancar con configuración inválida (test o ejecución local).
- `security-audit` sin secretos expuestos.

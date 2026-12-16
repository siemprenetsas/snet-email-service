---
name: file-storage
description: Almacenamiento de archivos con IFileStorage (S3 en producción, disco local en desarrollo), rutas por tenant y validación de subidas. Úsala al subir, leer o servir archivos.
---

# Almacenamiento de archivos

## Cuándo usarla
- Subir, descargar o borrar archivos (adjuntos, imágenes, importaciones, exportaciones).
- Generar enlaces de descarga temporales.

## Reglas
1. Usa solo `IFileStorage` (`Core.Infrastructure.Storage`). Implementaciones: `S3FileStorage` (producción) y `LocalFileStorage` (desarrollo), elegidas por configuración.
2. Clave del objeto generada por el servidor con `StorageKeys`: en el almacén privado `"{tenantId}/{module}/{yyyy}/{MM}/{Guid.CreateVersion7()}{ext}"`; en el público, ver abajo. Nunca uses el nombre que envía el usuario como ruta.
3. Guarda en BD los metadatos (clave, nombre original, content type, tamaño, tenant). El nombre original solo para mostrar.
4. Valida en el servidor: tamaño máximo (Options), extensión y content type permitidos (lista blanca), y si aplica la firma del archivo.
5. Lectura en streaming (`OpenReadAsync`), sin cargar archivos grandes en memoria.
6. Descargas del almacén privado: URL prefirmada de corta duración o endpoint que verifica permiso y tenant antes de servir (`GetDownloadUrlAsync` se agrega con el primer caso de uso que lo necesite).
7. Al borrar la entidad, borra el objeto vía evento de dominio (no en la misma transacción).
8. Buckets privados; lo que deba leerse sin sesión va al almacén público y se sirve solo por el CDN.

## Almacenes público y privado

`IFileStorage` trabaja con dos almacenes (`FileStore`), cada uno en su propio bucket **privado**:

| Almacén | Uso | Cómo se lee |
|---|---|---|
| `Public` | Archivos que deben leerse sin sesión desde fuera de la app (por ejemplo, imágenes incrustadas en contenido enviado a terceros) | Por el CDN (CloudFront con control de acceso al origen, OAC): `GetPublicUrl(key)` da la URL permanente del dominio propio del CDN. El bucket bloquea el acceso público y no lista objetos. |
| `Private` | Todo lo demás (importaciones, exportaciones, adjuntos) | Desde el backend tras verificar permiso y tenant, o con URL prefirmada de corta duración. |

Reglas del almacén público:
- Clave `"{module}/{yyyy}/{MM}/{token}{ext}"` con un token aleatorio de 128 bits y **sin tenantId** (la URL sale de la app). Cada subida usa una clave nueva: los objetos son inmutables y se sirven con `Cache-Control: public, max-age=31536000, immutable` y `Content-Disposition: inline`.
- Solo formatos seguros validados por la **firma** del archivo (no por la extensión ni el content type del cliente). Nada que pueda ejecutar scripts (SVG, HTML).
- Cuota de bytes por tenant (Options) para que el CDN no sirva de alojamiento gratuito.
- Sin ACL: el acceso lo controlan la política del bucket y el OAC.
- En desarrollo (`Storage:Provider=Local`) la Api sirve la carpeta pública en `/media` con las mismas cabeceras y `Content-Security-Policy: default-src 'none'; sandbox`.

## Ejemplo
```csharp
internal interface IFileStorage
{
    Task UploadAsync(FileStore store, string key, Stream content, string contentType, CancellationToken ct);
    Task<Stream> OpenReadAsync(FileStore store, string key, CancellationToken ct);
    Task DeleteAsync(FileStore store, string key, CancellationToken ct);
    Uri GetPublicUrl(string key);
}

// En un handler: archivo privado del tenant
var key = StorageKeys.Private(tenant.TenantId!.Value, "projects", ".pdf", clock.GetUtcNow());
await storage.UploadAsync(FileStore.Private, key, request.File.OpenReadStream(), "application/pdf", ct);
```

## Prohibido
- Usar el nombre de archivo del cliente en la ruta (path traversal).
- Archivos en la base de datos (`bytea`) salvo casos mínimos justificados.
- Buckets públicos o ACL públicas. Las URLs permanentes solo existen para el almacén público, a través del CDN.
- SDK de AWS directo fuera de `S3FileStorage`.

## Verificación
- Test de integración con `LocalFileStorage`: subida válida, tipo no permitido (400), archivo con extensión engañosa (400), tamaño o cuota excedidos (400), acceso de otro tenant (404) y cabeceras de `/media`.
- Test de contrato de `S3FileStorage` (peticiones registradas): sin ACL y con las cabeceras del almacén público.

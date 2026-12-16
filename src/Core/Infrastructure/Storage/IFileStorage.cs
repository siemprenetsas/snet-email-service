namespace Core.Infrastructure.Storage;

// Almacén lógico (ver skill `file-storage`). Cada uno corresponde a un bucket privado:
//  - Public: lo sirve el CDN (CloudFront con control de acceso al origen). Solo para objetos que deben leerse sin
//    sesión, como las imágenes de las plantillas. Los objetos son inmutables: cada subida usa una clave nueva.
//  - Private: nunca se sirve directamente; se lee desde el backend tras verificar permiso y tenant.
internal enum FileStore
{
    Public,
    Private,
}

// Único punto de acceso a archivos. Implementaciones: S3FileStorage (producción) y LocalFileStorage (desarrollo).
internal interface IFileStorage
{
    // Guarda el objeto. En el almacén público agrega caché inmutable y `Content-Disposition: inline`.
    Task UploadAsync(FileStore store, string key, Stream content, string contentType, CancellationToken cancellationToken);

    // Lectura en streaming: quien llama libera el Stream.
    Task<Stream> OpenReadAsync(FileStore store, string key, CancellationToken cancellationToken);

    Task DeleteAsync(FileStore store, string key, CancellationToken cancellationToken);

    // URL permanente del CDN para un objeto del almacén público.
    Uri GetPublicUrl(string key);
}

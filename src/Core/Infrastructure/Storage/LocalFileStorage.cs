using Microsoft.Extensions.Options;

namespace Core.Infrastructure.Storage;

// Disco local para desarrollo, tests y el compose local. Cada almacén es una carpeta bajo la raíz; el público lo
// sirve la Api en /media (LocalMediaEndpoint) imitando al CDN.
internal sealed class LocalFileStorage(IOptions<StorageOptions> options) : IFileStorage
{
    private readonly string _root = Path.GetFullPath(options.Value.Local.RootPath);
    private readonly string _baseUrl = options.Value.Public.BaseUrl.TrimEnd('/');

    public async Task UploadAsync(FileStore store, string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        string path = Resolve(store, key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Escribe en un temporal y renombra: un lector nunca ve un archivo a medias.
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        await using (FileStream file = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await content.CopyToAsync(file, cancellationToken);
        }

        File.Move(temporary, path, overwrite: true);
    }

    public Task<Stream> OpenReadAsync(FileStore store, string key, CancellationToken cancellationToken)
    {
        string path = Resolve(store, key);
        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(FileStore store, string key, CancellationToken cancellationToken)
    {
        File.Delete(Resolve(store, key));
        return Task.CompletedTask;
    }

    public Uri GetPublicUrl(string key)
    {
        _ = Resolve(FileStore.Public, key);
        return new Uri($"{_baseUrl}/{key}");
    }

    // Ruta física de un objeto del almacén público, si la clave es válida y el archivo existe.
    public bool TryGetPublicFile(string key, out string path)
    {
        path = string.Empty;
        if (!StorageKeys.IsValid(key))
        {
            return false;
        }

        path = Resolve(FileStore.Public, key);
        return File.Exists(path);
    }

    // La clave valida su formato y, además, la ruta final debe quedar dentro de la carpeta del almacén.
    private string Resolve(FileStore store, string key)
    {
        if (!StorageKeys.IsValid(key))
        {
            throw new ArgumentException("La clave del objeto no es válida.", nameof(key));
        }

        string folder = Path.Combine(_root, store == FileStore.Public ? "public" : "private") + Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(folder, key));
        if (!path.StartsWith(folder, StringComparison.Ordinal))
        {
            throw new ArgumentException("La clave del objeto sale de su almacén.", nameof(key));
        }

        return path;
    }
}

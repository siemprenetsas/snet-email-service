using Amazon.S3;
using Amazon.S3.Model;

using Microsoft.Extensions.Options;

namespace Core.Infrastructure.Storage;

// Amazon S3 (único lugar del código que usa el SDK de AWS para archivos). Ambos buckets son privados: el público
// lo lee solo CloudFront mediante OAC, así que aquí no se usan ACL ni políticas públicas.
internal sealed class S3FileStorage(IAmazonS3 s3, IOptions<StorageOptions> options) : IFileStorage
{
    // Las claves del almacén público son únicas por subida: el contenido nunca cambia.
    public const string PublicCacheControl = "public, max-age=31536000, immutable";

    private readonly StorageOptions _options = options.Value;

    public async Task UploadAsync(FileStore store, string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        EnsureValid(key);
        var request = new PutObjectRequest
        {
            BucketName = Bucket(store),
            Key = key,
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
        };
        if (store == FileStore.Public)
        {
            request.Headers.CacheControl = PublicCacheControl;
            request.Headers.ContentDisposition = "inline";
        }

        await s3.PutObjectAsync(request, cancellationToken);
    }

    public async Task<Stream> OpenReadAsync(FileStore store, string key, CancellationToken cancellationToken)
    {
        EnsureValid(key);
        GetObjectResponse response = await s3.GetObjectAsync(Bucket(store), key, cancellationToken);
        return response.ResponseStream;
    }

    public async Task DeleteAsync(FileStore store, string key, CancellationToken cancellationToken)
    {
        EnsureValid(key);
        await s3.DeleteObjectAsync(Bucket(store), key, cancellationToken);
    }

    public Uri GetPublicUrl(string key)
    {
        EnsureValid(key);
        return new Uri($"{_options.Public.BaseUrl.TrimEnd('/')}/{key}");
    }

    private string Bucket(FileStore store) => (store == FileStore.Public ? _options.Public.Bucket : _options.Private.Bucket)!;

    private static void EnsureValid(string key)
    {
        if (!StorageKeys.IsValid(key))
        {
            throw new ArgumentException("La clave del objeto no es válida.", nameof(key));
        }
    }
}

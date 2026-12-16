using Amazon;
using Amazon.S3;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Core.Infrastructure.Storage;

public static class StorageExtensions
{
    // Registra IFileStorage según Storage:Provider (ver skill `file-storage`).
    public static IHostApplicationBuilder AddStorage(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<StorageOptions>()
            .BindConfiguration(StorageOptions.SectionName)
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<StorageOptions>, StorageOptionsValidator>();

        builder.Services.AddSingleton<LocalFileStorage>();
        builder.Services.AddSingleton<IAmazonS3>(services =>
        {
            S3StoreOptions s3 = services.GetRequiredService<IOptions<StorageOptions>>().Value.S3;
            var config = new AmazonS3Config { RegionEndpoint = RegionEndpoint.GetBySystemName(s3.Region) };
            if (!string.IsNullOrWhiteSpace(s3.ServiceUrl))
            {
                config.ServiceURL = s3.ServiceUrl;
                config.ForcePathStyle = true;
            }

            // Credenciales: cadena estándar del SDK (variables AWS_* o el rol de la máquina).
            return new AmazonS3Client(config);
        });
        builder.Services.AddSingleton<IFileStorage>(services =>
            services.GetRequiredService<IOptions<StorageOptions>>().Value.Provider == StorageProvider.S3
                ? ActivatorUtilities.CreateInstance<S3FileStorage>(services)
                : services.GetRequiredService<LocalFileStorage>());

        return builder;
    }

    // Con el proveedor Local, la Api sirve el almacén público en /media como lo haría el CDN: anónimo, caché
    // inmutable, sin interpretar el contenido (nosniff) y sin ejecutar nada si se abre directamente (CSP sandbox).
    public static IEndpointRouteBuilder MapLocalMedia(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        if (app.ServiceProvider.GetRequiredService<IOptions<StorageOptions>>().Value.Provider != StorageProvider.Local)
        {
            return app;
        }

        var types = new FileExtensionContentTypeProvider();
        app.MapGet("/media/{**key}", (string key, LocalFileStorage storage, HttpResponse response) =>
            {
                if (!storage.TryGetPublicFile(key, out string path) || !types.TryGetContentType(path, out string? contentType))
                {
                    return Results.NotFound();
                }

                response.Headers.CacheControl = S3FileStorage.PublicCacheControl;
                response.Headers.ContentDisposition = "inline";
                response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
                return Results.File(path, contentType);
            })
            .AllowAnonymous()
            .ExcludeFromDescription();

        return app;
    }
}

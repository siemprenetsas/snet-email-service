using Core.Infrastructure.Persistence;
using Core.Infrastructure.Storage;
using Core.Modules.Templates.Contracts;
using Core.Shared;
using Core.Shared.Http;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Templates;

// Sube una imagen para usarla en las plantillas y devuelve su URL pública (CDN). La clave la genera el servidor; el
// nombre original solo se guarda para mostrarlo.
public static partial class UploadTemplateAsset
{
    public sealed record Response(Guid Id, string Url, string FileName, string ContentType, long Size, DateTimeOffset CreatedAt);

    [WolverineIgnore]
    internal sealed partial class Handler(
        IDbContextOutbox<AppDbContext> outbox, IFileStorage storage, IAuditLog audit, TimeProvider clock,
        IOptions<TemplateAssetOptions> options, ILogger<Handler> logger)
    {
        public async Task<Result<Response>> Handle(IFormFile? file, CancellationToken cancellationToken)
        {
            TemplateAssetOptions limits = options.Value;
            if (file is null || file.Length == 0)
            {
                return TemplateErrors.AssetRequired;
            }

            if (file.Length > limits.MaxFileBytes)
            {
                return TemplateErrors.AssetTooLarge(limits.MaxFileBytes);
            }

            await using Stream content = file.OpenReadStream();
            byte[] header = new byte[ImageFormats.HeaderLength];
            int read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
            if (ImageFormats.Detect(header.AsSpan(0, read)) is not { } format)
            {
                return TemplateErrors.AssetUnsupported;
            }

            AppDbContext db = outbox.DbContext;
            long used = await db.Set<TemplateAsset>().SumAsync(a => (long?)a.Size, cancellationToken) ?? 0;
            if (used + file.Length > limits.TenantQuotaBytes)
            {
                return TemplateErrors.AssetQuotaExceeded;
            }

            content.Position = 0;
            string key = StorageKeys.Public("templates", format.Extension, clock.GetUtcNow());
            await storage.UploadAsync(FileStore.Public, key, content, format.ContentType, cancellationToken);

            TemplateAsset asset = TemplateAsset.Create(key, storage.GetPublicUrl(key), file.FileName, format.ContentType, file.Length);
            db.Set<TemplateAsset>().Add(asset);
            audit.RecordBusiness("templates.asset.uploaded", nameof(TemplateAsset), asset.Id,
                new { asset.StorageKey, asset.ContentType, asset.Size });
            try
            {
                await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            }
            catch
            {
                // Sin registro en la base, el objeto quedaría huérfano (y público): se borra antes de propagar el error.
                await storage.DeleteAsync(FileStore.Public, key, CancellationToken.None);
                LogOrphanDeleted(logger, key);
                throw;
            }

            return new Response(asset.Id, asset.Url, asset.FileName, asset.ContentType, asset.Size, asset.CreatedAt);
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "Se borró la imagen {Key} porque no se pudo registrar en la base.")]
        private static partial void LogOrphanDeleted(ILogger logger, string key);
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/assets",
                async (IFormFile file, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(file, cancellationToken))
                    .ToHttpResult(response => TypedResults.Created(response.Url, response)))
            .WithName(nameof(UploadTemplateAsset))
            .WithSummary("Sube una imagen para las plantillas")
            // El antiforgery de ASP.NET exige su token en formularios; las peticiones con cookie ya pasan por
            // CsrfProtectionMiddleware (Fetch Metadata y Origin), igual que el resto de la Api.
            .DisableAntiforgery()
            .WithFormOptions(multipartBodyLengthLimit: TemplateAssetOptions.UploadLimitBytes)
            .RequirePermission(TemplatesPermissions.Write);
}

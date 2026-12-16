using Core.Infrastructure.Persistence;
using Core.Shared;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace Core.Modules.Templates;

// Caché de las versiones publicadas ya parseadas (ver skills `caching` y `email-templates`). Las versiones
// publicadas son inmutables, así que la entrada no se invalida: solo vence. Vive solo en memoria (L1): el árbol de
// Fluid no se serializa a Redis. La clave incluye el tenant y la consulta está filtrada por él.
internal sealed class CompiledTemplateCache(HybridCache cache, AppDbContext db, ITenantContext tenant)
{
    private static readonly HybridCacheEntryOptions Options = new()
    {
        Expiration = TimeSpan.FromHours(1),
        LocalCacheExpiration = TimeSpan.FromHours(1),
        Flags = HybridCacheEntryFlags.DisableDistributedCache,
    };

    public async Task<CompiledTemplate?> GetPublishedAsync(Guid versionId, CancellationToken cancellationToken)
    {
        // Comprobación barata antes de usar la caché: nunca se cachea una versión inexistente o en borrador.
        bool published = await db.Set<TemplateVersion>()
            .AnyAsync(v => v.Id == versionId && v.Status == TemplateVersionStatus.Published, cancellationToken);
        if (!published)
        {
            return null;
        }

        return await cache.GetOrCreateAsync(
            $"templates:compiled:{tenant.TenantId}:{versionId}",
            (db, versionId),
            static async (state, token) =>
            {
                TemplateContent content = await state.db.Set<TemplateVersion>().AsNoTracking()
                    .Where(v => v.Id == state.versionId)
                    .Select(v => new TemplateContent(v.Subject, v.Html, v.Text, null))
                    .SingleAsync(token);
                return TemplateEngine.Analyze(content).Compiled!;
            },
            Options,
            cancellationToken: cancellationToken);
    }
}

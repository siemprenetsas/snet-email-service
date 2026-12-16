using Core.Infrastructure.Persistence;
using Core.Modules.Templates.Contracts;
using Core.Modules.Tenants.Contracts;
using Core.Shared;

using Microsoft.EntityFrameworkCore;

namespace Core.Modules.Templates;

internal sealed class TemplatesApi(AppDbContext db, ITenantContext tenant, ITenantsApi tenants, TemplateEngine engine,
    CompiledTemplateCache cache) : ITemplatesApi
{
    public async Task<Result<PublishedTemplate>> GetPublishedAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var template = await db.Set<Template>().AsNoTracking()
            .Where(t => t.Id == templateId)
            .Select(t => new { t.Id, t.Name, t.Status, t.PublishedVersionId, t.PublishedNumber })
            .SingleOrDefaultAsync(cancellationToken);
        if (template is null)
        {
            return TemplateErrors.NotFound;
        }

        if (template.Status == TemplateStatus.Archived)
        {
            return TemplateErrors.Archived;
        }

        return template.PublishedVersionId is { } versionId
            ? new PublishedTemplate(template.Id, template.Name, versionId, template.PublishedNumber!.Value)
            : TemplateErrors.NotPublished;
    }

    public async Task<Result<RenderedTemplate>> RenderAsync(Guid versionId, TemplateRenderModel model, CancellationToken cancellationToken)
    {
        CompiledTemplate? compiled = await cache.GetPublishedAsync(versionId, cancellationToken);
        if (compiled is null || tenant.TenantId is not Guid tenantId)
        {
            return TemplateErrors.VersionNotFound;
        }

        string tenantName = (await tenants.GetAsync(tenantId, cancellationToken))?.Name ?? string.Empty;
        return await engine.RenderAsync(compiled, TemplateModel.ForRecipient(tenantName, model), cancellationToken);
    }
}

using Core.Modules.Templates.Contracts;
using Core.Shared;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Modules.Templates;

// Plantillas Liquid versionadas, motor Fluid en sandbox, vista previa e imágenes (ver skill `email-templates`).
internal sealed class TemplatesModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<TemplateAssetOptions>()
            .BindConfiguration(TemplateAssetOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<TemplateEngine>();
        services.AddScoped<CompiledTemplateCache>();
        services.AddScoped<TemplatePreviewRenderer>();
        services.AddScoped<ITemplatesApi, TemplatesApi>();

        services.AddScoped<ListTemplates.Handler>();
        services.AddScoped<CreateTemplate.Handler>();
        services.AddScoped<GetTemplate.Handler>();
        services.AddScoped<UpdateTemplate.Handler>();
        services.AddScoped<PublishTemplate.Handler>();
        services.AddScoped<DiscardTemplateDraft.Handler>();
        services.AddScoped<ListTemplateVersions.Handler>();
        services.AddScoped<GetTemplateVersion.Handler>();
        services.AddScoped<RestoreTemplateVersion.Handler>();
        services.AddScoped<ArchiveTemplate.Handler>();
        services.AddScoped<UnarchiveTemplate.Handler>();
        services.AddScoped<RenderTemplatePreview.Handler>();
        services.AddScoped<PreviewTemplateSource.Handler>();
        services.AddScoped<UploadTemplateAsset.Handler>();
        services.AddScoped<ListTemplateAssets.Handler>();
        services.AddScoped<ArchiveTemplateAsset.Handler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/templates").WithTags("Templates");
        ListTemplates.Map(group);
        CreateTemplate.Map(group);
        GetTemplate.Map(group);
        UpdateTemplate.Map(group);
        PublishTemplate.Map(group);
        DiscardTemplateDraft.Map(group);
        ListTemplateVersions.Map(group);
        GetTemplateVersion.Map(group);
        RestoreTemplateVersion.Map(group);
        ArchiveTemplate.Map(group);
        UnarchiveTemplate.Map(group);
        RenderTemplatePreview.Map(group);
        PreviewTemplateSource.Map(group);
        UploadTemplateAsset.Map(group);
        ListTemplateAssets.Map(group);
        ArchiveTemplateAsset.Map(group);
    }
}

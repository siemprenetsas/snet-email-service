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
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/templates").WithTags("Templates");
        _ = group;
    }
}

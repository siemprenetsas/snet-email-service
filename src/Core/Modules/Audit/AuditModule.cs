using Core.Infrastructure.Persistence;
using Core.Infrastructure;
using Core.Infrastructure.Auth;
using Wolverine;
using Core.Shared;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Modules.Audit;

// Auditoría núcleo (ver skill `auditing`): IAuditLog, cambios de entidades y particiones. El visor llega en F8.
internal sealed class AuditModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        if (!BuildTimeDocument.IsGenerating)
        {
            services.ConfigureWolverine(options => options.BatchMessagesOf<RecordApiRequest>(b =>
            {
                b.BatchSize = 100;
                b.TriggerTime = TimeSpan.FromMilliseconds(250);
            }));
        }
        services.AddScoped<AuditActorProvider>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IAppSaveChangesInterceptor, AuditTrailInterceptor>();
        services.AddScoped<IDatabaseInitializer, AuditPartitionsInitializer>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
    }
}
using Core.Infrastructure.Persistence;
using Core.Modules.Tenants.Contracts;
using Core.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Modules.Tenants;

internal sealed class TenantsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ITenantsApi, TenantsApi>();
        services.AddScoped<IDatabaseInitializer, PlansSeeder>();

        services.AddScoped<CreateTenant.Handler>();
        services.AddScoped<ListTenants.Handler>();
        services.AddScoped<ListPlans.Handler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/tenants").WithTags("Tenants");
        CreateTenant.Map(group);
        ListTenants.Map(group);
        ListPlans.Map(group);
    }
}

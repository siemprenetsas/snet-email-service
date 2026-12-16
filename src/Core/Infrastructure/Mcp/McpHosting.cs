using System.Security.Claims;

using Core.Infrastructure.Auth;
using Core.Shared;
using Core.Shared.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Extensions.Tasks;

namespace Core.Infrastructure.Mcp;

internal static class McpHosting
{
    public static IMcpServerBuilder AddPlatformMcp(this IServiceCollection services)
    {
        var store = new PostgresTaskStore();
        services.AddSingleton(store);
        services.AddScoped<McpConfirmation>();
        return services.AddMcpServer()
            .WithHttpTransport(o => o.SessionMode = HttpServerSessionMode.Stateless)
            .AddAuthorizationFilters()
            .WithTasks(store);
    }

    public static void MapPlatformMcp(this WebApplication app)
    {
        app.MapMcp("/mcp").RequireAuthorization().ExcludeFromDescription();
    }
}

internal sealed class McpRequestMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, PostgresTaskStore store, OAuthOrigin origin,
        ITenantContext tenant, IServiceScopeFactory scopes, TimeProvider clock)
    {
        if (!context.Request.Path.StartsWithSegments("/mcp"))
        {
            await next(context);
            return;
        }

        if (!context.Request.IsHttps || (context.Request.Headers.Origin.Count > 0 &&
            context.Request.Headers.Origin.ToString() != origin.Issuer.TrimEnd('/')))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (tenant.TenantId is not Guid id || context.User.FindFirstValue(AppClaimTypes.CredentialId) is not string credential)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = $"Bearer resource_metadata=\"{origin.Issuer}.well-known/oauth-protected-resource/mcp\", scope=\"{IntegrationScopes.Read}\"";
            return;
        }

        store.Bind(new PostgresTaskStore.Owner(id, credential, scopes, clock));
        try
        {
            await next(context);
        }
        finally
        {
            store.Bind(null);
        }
    }
}
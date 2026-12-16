using Core.Infrastructure.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http;
using StackExchange.Redis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Core.Infrastructure.Auth;

// Seguridad transversal de la Api: autorización por permisos, rate limiting, IP real detrás del proxy,
// CSRF (Fetch Metadata) y cabeceras de seguridad (ver skills `authorization` y `authentication`).
public static class ApiSecurityExtensions
{
    public static IHostApplicationBuilder AddApiSecurity(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();

        builder.Services.AddOptions<AuthRateLimitOptions>()
            .BindConfiguration(AuthRateLimitOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        // Solo se confía en X-Forwarded-For de las redes configuradas (el proxy de Dokploy, la red de Docker).
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            foreach (string network in ReadNetworks(builder.Configuration))
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });

        return builder;
    }

    // Orden: IP real → cabeceras → CSRF → OAuth → autenticación → uso → límites → autorización → idempotencia.
    public static WebApplication UseApiSecurity(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseForwardedHeaders();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) &&
                !request.Path.StartsWithSegments("/mcp") &&
                context.GetEndpoint()?.Metadata.GetMetadata<Core.Shared.Http.PublicIntegration>() is null)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            try
            {
                await next(context);
            }
            catch (RedisException) when (!context.Response.HasStarted)
            {
                await Results.Problem(statusCode: 503, title: "El servicio distribuido no está disponible.").ExecuteAsync(context);
            }
        });
        app.UseMiddleware<CsrfProtectionMiddleware>();
        app.UseMiddleware<OAuthRequestMiddleware>();
        app.UseAuthentication();
        app.UseMiddleware<UsageMiddleware>();
        app.UseMiddleware<IntegrationLimits>();
        app.UseMiddleware<Core.Infrastructure.Mcp.McpRequestMiddleware>();
        app.UseAuthorization();
        app.UseMiddleware<IdempotencyMiddleware>();

        return app;
    }

    private static string[] ReadNetworks(IConfiguration configuration) =>
        (configuration["ForwardedHeaders:KnownNetworks"] ?? string.Empty)
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
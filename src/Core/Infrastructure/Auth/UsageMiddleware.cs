using System.Diagnostics;
using System.Security.Claims;

using Core.Infrastructure.Persistence;
using Core.Shared;
using Core.Shared.Http;
using Core.Shared.Security;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using Wolverine.EntityFrameworkCore;

namespace Core.Infrastructure.Auth;

public sealed record RecordApiRequest(Guid Id, DateTimeOffset At, Guid? TenantId, Guid? UserId, string? Credential,
    string? Client, string Operation, int Status, long Milliseconds, string? Ip, string? Trace);

internal sealed class UsageMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenant, TimeProvider clock, IServiceScopeFactory scopes)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<PublicIntegration>() is null && !context.Request.Path.StartsWithSegments("/mcp"))
        {
            await next(context);
            return;
        }

        long started = Stopwatch.GetTimestamp();
        int status = 500;
        try
        {
            await next(context);
            status = context.Response.StatusCode;
        }
        finally
        {
            // El contexto independiente evita guardar accidentalmente cambios de un handler fallido.
            await using var scope = scopes.CreateAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<IDbContextOutbox<AppDbContext>>();
            outbox.TenantId = tenant.TenantId?.ToString();
            string operation = context.Items["mcp.operation"] as string ??
                endpoint?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? "mcp";
            IntegrationMetrics.Duration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                new KeyValuePair<string, object?>("operation", operation), new KeyValuePair<string, object?>("status", status));
            if (status == 401)
            {
                scope.ServiceProvider.GetRequiredService<IAuditLog>().RecordSecurity("security.integration.rejected",
                    new { operation }, tenantId: tenant.TenantId);
            }
            await outbox.PublishAsync(new RecordApiRequest(Guid.CreateVersion7(), clock.GetUtcNow(), tenant.TenantId,
                tenant.UserId, context.User.FindFirstValue(AppClaimTypes.CredentialId), context.User.FindFirstValue(AppClaimTypes.OAuthClient),
                operation, status, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                context.Connection.RemoteIpAddress?.ToString(), Activity.Current?.TraceId.ToString()));
            await outbox.SaveChangesAndFlushMessagesAsync(CancellationToken.None);
        }
    }
}
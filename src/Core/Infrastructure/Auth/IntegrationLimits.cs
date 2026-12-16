using System.Globalization;
using System.Security.Claims;

using Core.Shared.Http;
using Core.Shared.Security;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

using StackExchange.Redis;

namespace Core.Infrastructure.Auth;

internal sealed class IntegrationLimits(RequestDelegate next)
{
    private const string Increment = """
        local n = redis.call('INCR', KEYS[1])
        if n == 1 then redis.call('EXPIRE', KEYS[1], ARGV[1]) end
        return n
        """;

    public async Task InvokeAsync(HttpContext context, IConnectionMultiplexer connection,
        IOptions<AuthRateLimitOptions> auth, IConfiguration config)
    {
        var request = context.Request;
        var endpoint = context.GetEndpoint();
        bool mcp = request.Path.StartsWithSegments("/mcp");
        bool api = PublicIntegration.IsIntegrationRequest(context);
        string? policyName = endpoint?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        string ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (policyName == RateLimitPolicies.Auth &&
            !await AllowAsync(connection, context, "auth:" + ip, auth.Value.PermitLimit, auth.Value.WindowSeconds))
        {
            return;
        }

        if (policyName == RateLimitPolicies.TemplatePreview)
        {
            string user = context.User.FindFirstValue(AppClaimTypes.CredentialId)
                ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ip;
            if (!await AllowAsync(connection, context, $"preview:{context.User.FindFirstValue(AppClaimTypes.TenantId)}:{user}",
                config.GetValue<int?>("RateLimiting:TemplatePreview:PermitLimit") ?? 120, 60))
            {
                return;
            }
        }

        if (api || mcp)
        {
            var credential = context.User.FindFirstValue(AppClaimTypes.CredentialId);
            string actor = credential is null ? ip : $"{context.User.FindFirstValue(AppClaimTypes.TenantId)}:{credential}";
            string policy = mcp ? "Mcp" : "Api";
            if (!await AllowAsync(connection, context, policy + ":" + actor,
                config.GetValue<int?>($"RateLimiting:{policy}:PermitLimit") ?? (mcp ? 60 : 120), 60))
            {
                return;
            }
        }

        await next(context);
    }

    internal static async Task<bool> AllowAsync(IConnectionMultiplexer connection, HttpContext context, string key, int limit, int seconds)
    {
        var db = connection.GetDatabase();
        RedisKey counter = "email:limits:" + key;
        long count = (long)await db.ScriptEvaluateAsync(Increment, [counter], [seconds]);
        if (count <= limit)
        {
            return true;
        }

        IntegrationMetrics.Rejected.Add(1);
        var ttl = await db.KeyTimeToLiveAsync(counter);
        context.Response.Headers.RetryAfter = Math.Max(1, Math.Ceiling(ttl?.TotalSeconds ?? seconds)).ToString(CultureInfo.InvariantCulture);
        await Results.Problem(statusCode: 429, title: "Demasiadas solicitudes.",
            extensions: new Dictionary<string, object?> { ["code"] = "common.rate_limited" }).ExecuteAsync(context);
        return false;
    }
}
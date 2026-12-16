using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

using StackExchange.Redis;

namespace Core.Infrastructure.Auth;

internal sealed record PendingConsent(string Query, string ClientId, string Name, string[] Scopes, string Browser);
internal sealed record ConsentDecision(PendingConsent Consent, Guid User, Guid Tenant, bool Approved);

internal sealed class ConsentStore(IConnectionMultiplexer connection, IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("oauth.pending.v1");

    public async Task<string> SaveAsync<T>(T data)
    {
        string token = Guid.NewGuid().ToString("N");
        await connection.GetDatabase().StringSetAsync(Key<T>(token), _protector.Protect(JsonSerializer.Serialize(data)), TimeSpan.FromMinutes(5));
        return token;
    }

    public async Task<T?> ReadAsync<T>(string token, bool consume)
    {
        if (!Guid.TryParseExact(token, "N", out _))
        {
            return default;
        }

        var db = connection.GetDatabase();
        string? data = consume ? await db.StringGetDeleteAsync(Key<T>(token)) : await db.StringGetAsync(Key<T>(token));
        return data is null ? default : JsonSerializer.Deserialize<T>(_protector.Unprotect(data));
    }

    private static RedisKey Key<T>(string token) => $"oauth:{typeof(T).Name}:{token}";
}

internal sealed class OAuthRequestMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ConsentStore store, IConnectionMultiplexer redis,
        Microsoft.Extensions.Options.IOptions<AuthRateLimitOptions> limits)
    {
        var request = context.Request;
        if (request.Path.StartsWithSegments("/connect"))
        {
            if (!await IntegrationLimits.AllowAsync(redis, context, "auth:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                limits.Value.PermitLimit, limits.Value.WindowSeconds))
            {
                return;
            }

            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            if (request.Path == "/connect/authorize" && request.Query.TryGetValue("continuation", out var handle))
            {
                var decision = await store.ReadAsync<ConsentDecision>(handle.ToString(), true);
                if (decision is null || decision.Consent.Browser != request.Cookies["__Host-consent"])
                {
                    context.Response.StatusCode = 400;
                    return;
                }

                request.QueryString = new QueryString(decision.Consent.Query);
                context.Items[typeof(ConsentDecision)] = decision;
            }
        }

        await next(context);
        if (request.Path.StartsWithSegments("/connect") && context.Response.StatusCode >= 400)
        {
            IntegrationMetrics.OAuthErrors.Add(1);
        }
    }
}
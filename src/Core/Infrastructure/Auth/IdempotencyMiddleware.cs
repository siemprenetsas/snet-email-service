using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Core.Shared.Http;
using Core.Shared.Security;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

using StackExchange.Redis;

namespace Core.Infrastructure.Auth;

internal sealed class IdempotencyMiddleware(RequestDelegate next, IDataProtectionProvider protection, IConfiguration config)
{
    private sealed record Replay(string Fingerprint, int Status, string? ContentType, string? Location, byte[] Body);
    private readonly IDataProtector _protector = protection.CreateProtector("email.idempotency.v1");

    public async Task InvokeAsync(HttpContext context, IConnectionMultiplexer redis)
    {
        if (PublicIntegration.Of(context)?.RequiresIdempotency != true || !PublicIntegration.IsIntegrationRequest(context))
        {
            await next(context);
            return;
        }

        var request = context.Request;
        string header = request.Headers["Idempotency-Key"].ToString();
        if (string.IsNullOrWhiteSpace(header) || header.Length > 128 || header.Contains(','))
        {
            await Results.Problem(statusCode: 400, title: "Idempotency-Key es obligatorio.").ExecuteAsync(context);
            return;
        }

        request.EnableBuffering();
        string hash = Convert.ToHexString(await SHA256.HashDataAsync(request.Body, context.RequestAborted));
        request.Body.Position = 0;
        string actor = $"{context.User.FindFirstValue(AppClaimTypes.TenantId)}:{context.User.FindFirstValue(AppClaimTypes.CredentialId)}";
        string operation = $"{request.Method}|{request.Path}|{header}";
        RedisKey key = $"email:idempotency:{actor}:{Digest(operation)}";
        string fingerprint = Digest($"{request.QueryString}|{request.ContentType}|{hash}");
        var db = redis.GetDatabase();
        TimeSpan duration = TimeSpan.FromHours(config.GetValue("Idempotency:Hours", 24));
        string reservation = Guid.NewGuid().ToString("N");
        var response = context.Response;
        if (!await db.StringSetAsync(key, reservation, duration, When.NotExists))
        {
            string? stored = await db.StringGetAsync(key);
            if (stored is null || stored.Length == 32)
            {
                await Results.Problem(statusCode: 409, title: "La operación está en curso.").ExecuteAsync(context);
                return;
            }

            var replay = JsonSerializer.Deserialize<Replay>(_protector.Unprotect(stored))!;
            if (replay.Fingerprint != fingerprint)
            {
                await Results.Problem(statusCode: 409, title: "La clave corresponde a otra solicitud.").ExecuteAsync(context);
                return;
            }

            response.StatusCode = replay.Status;
            response.ContentType = replay.ContentType;
            response.Headers.Location = replay.Location;
            await response.Body.WriteAsync(replay.Body, context.RequestAborted);
            return;
        }

        var original = response.Body;
        using var buffer = new MemoryStream();
        response.Body = buffer;
        try
        {
            await next(context);
            var result = new Replay(fingerprint, response.StatusCode, response.ContentType, response.Headers.Location, buffer.ToArray());
            string value = _protector.Protect(JsonSerializer.Serialize(result));
            await db.ScriptEvaluateAsync("""
                if redis.call('GET', KEYS[1]) == ARGV[1] then
                    return redis.call('SET', KEYS[1], ARGV[2], 'KEEPTTL')
                end
                """, [key], [reservation, value]);
            await original.WriteAsync(result.Body, context.RequestAborted);
        }
        finally
        {
            response.Body = original;
        }
    }

    private static string Digest(string input) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
}
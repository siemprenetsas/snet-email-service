using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

using Core.Shared;
using Core.Shared.Security;

using Microsoft.AspNetCore.Http;

using ModelContextProtocol.Protocol;

using StackExchange.Redis;

namespace Core.Infrastructure.Mcp;

internal sealed class McpConfirmation(IConnectionMultiplexer redis, ITenantContext tenant, IHttpContextAccessor http)
{
    public async Task<bool> ConfirmAsync(CallToolRequestParams request, string permission, string canonicalArguments, string impact)
    {
        string? actor = http.HttpContext?.User.FindFirstValue(AppClaimTypes.CredentialId);
        if (tenant.TenantId is null || actor is null || !tenant.HasPermission(permission))
        {
            return false;
        }

        var db = redis.GetDatabase();
        string binding = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{request.Name}|{permission}|{canonicalArguments}")));
        string prefix = $"mcp:confirm:{tenant.TenantId}:{actor}:";
        if (request.InputResponses is null)
        {
            string state = Guid.NewGuid().ToString("N");
            await db.StringSetAsync(prefix + state, binding, TimeSpan.FromMinutes(5));
            throw new InputRequiredException(new Dictionary<string, InputRequest>
            {
                ["confirm"] = InputRequest.ForElicitation(new ElicitRequestParams
                {
                    Message = impact,
                    RequestedSchema = new()
                    {
                        Properties = new Dictionary<string, ElicitRequestParams.PrimitiveSchemaDefinition>
                        { ["confirm"] = new ElicitRequestParams.BooleanSchema() },
                    },
                }),
            }, state);
        }

        if (!Guid.TryParseExact(request.RequestState, "N", out _) ||
            await db.StringGetDeleteAsync(prefix + request.RequestState) != binding ||
            !request.InputResponses.TryGetValue("confirm", out var answer))
        {
            return false;
        }

        var result = answer.Deserialize(InputResponse.ElicitResultJsonTypeInfo);
        return result?.IsAccepted == true && result.Content?.TryGetValue("confirm", out var value) == true &&
            value.ValueKind == System.Text.Json.JsonValueKind.True;
    }
}
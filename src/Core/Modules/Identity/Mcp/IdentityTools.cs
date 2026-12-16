using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using Core.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Server;

namespace Core.Modules.Identity.Mcp;

[McpServerToolType]
internal sealed class IdentityTools(GetIntegrationIdentity.Handler handler, IHttpContextAccessor http)
{
    [McpServerTool(Name = "get_integration_identity", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Consulta el tenant, la credencial y los permisos efectivos de esta integración.")]
    [Authorize(Policy = IdentityPermissions.IntegrationRead)]
    public async Task<CallToolResult> GetIdentityAsync(CancellationToken cancellationToken)
    {
        http.HttpContext!.Items["mcp.operation"] = "get_integration_identity";
        var result = await handler.Handle(cancellationToken);
        if (!result.IsSuccess)
        {
            return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = result.Error.Description }] };
        }

        var content = JsonSerializer.SerializeToElement(result.Value, JsonSerializerOptions.Web);
        return new CallToolResult { StructuredContent = content, Content = [new TextContentBlock { Text = content.GetRawText() }] };
    }
}
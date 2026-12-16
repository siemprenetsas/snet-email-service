using System.ComponentModel;
using System.Net.Http.Json;

using Core.Infrastructure.Mcp;
using Core.Modules.Identity;
using Core.Modules.Identity.Contracts;

using IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.Client;
using ModelContextProtocol.Extensions.Tasks;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace IntegrationTests.Modules.Identity;

public sealed class McpHarnessTests(ApiFactory factory) : IntegrationTest(factory)
{
    [McpServerToolType]
    internal sealed class TestTools(McpConfirmation confirmation)
    {
        [McpServerTool(Name = "test_work", ReadOnly = true, Destructive = false)]
        [Authorize(Policy = IdentityPermissions.IntegrationRead)]
        [Description("Operación de prueba en segundo plano")]
        public static async Task<string> Work(CancellationToken ct)
        {
            await Task.Delay(50, ct);
            return "completada";
        }

        [McpServerTool(Name = "test_archive", Destructive = true, ReadOnly = false)]
        [Authorize(Policy = IdentityPermissions.IntegrationRead)]
        [Description("Simulación de confirmación sin efectos")]
        public async Task<string> Archive(RequestContext<CallToolRequestParams> context) =>
            await confirmation.ConfirmAsync(context.Params!, IdentityPermissions.IntegrationRead, "1", "¿Archivar un registro?")
                ? "aceptado" : "cancelado";
    }

    [Fact]
    public async Task TestOnlyTools_RequireConfirmationAndPollDurableWork()
    {
        var data = new TestData(Factory);
        var admin = await data.MemberAsync(await data.TenantAsync(), TenantRole.Admin);
        var response = await admin.Client.PostAsJsonAsync("/api/v1/identity/api-keys",
            new CreateApiKey.Request("Prueba", [IdentityPermissions.IntegrationRead], null), Ct);
        var key = await response.Content.ReadFromJsonAsync<CreateApiKey.Response>(Ct);
        await using var host = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddMcpServer().WithTools<TestTools>()));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", key!.Secret);
        await using var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(client.BaseAddress!, "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
        }, client, ownsHttpClient: false);
        int prompts = 0;
        var options = new McpClientOptions
        {
            Handlers = new McpClientHandlers
            {
                ElicitationHandler = (_, _) =>
                {
                    prompts++;
                    return ValueTask.FromResult(new ElicitResult { Action = "decline" });
                },
            },
        };
        await using var mcp = await McpClient.CreateAsync(transport, options, cancellationToken: Ct);
        var tools = await mcp.ListToolsAsync(cancellationToken: Ct);
        tools.Count.ShouldBe(3);
        var result = await mcp.CallToolWithPollingAsync(new CallToolRequestParams { Name = "test_work" }, 50, Ct);
        result.IsError.ShouldNotBe(true);
        var confirmation = await mcp.CallToolAsync("test_archive", cancellationToken: Ct);
        prompts.ShouldBe(1);
        confirmation.Content.OfType<TextContentBlock>().Single().Text.ShouldBe("cancelado");
    }
}
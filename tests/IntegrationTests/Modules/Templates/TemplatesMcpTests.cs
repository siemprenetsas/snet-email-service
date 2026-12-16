using System.Net.Http.Json;
using System.Text.Json;

using Core.Modules.Identity;
using Core.Modules.Templates.Contracts;

using IntegrationTests.Infrastructure;

using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace IntegrationTests.Modules.Templates;

public sealed class TemplatesMcpTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Html = "<p>Hola {{ contact.first_name }}</p><a href=\"{{ unsubscribe_url }}\">Salir</a>";
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Writer_CreatesEditsPreviewsAndPublishesWithConfirmation()
    {
        Member admin = await _data.MemberAsync(await _data.TenantAsync("Acme"), TenantRole.Admin);
        bool accept = false;
        await using McpClient mcp = await ConnectAsync(
            await IssueKeyAsync(admin.Client, TemplatesPermissions.Read, TemplatesPermissions.Write), () => accept);

        IList<McpClientTool> tools = await mcp.ListToolsAsync(cancellationToken: Ct);
        tools.Select(t => t.Name).ShouldBe(
            ["list_templates", "get_template", "render_template_preview", "create_template", "update_template", "publish_template"],
            ignoreOrder: true);

        JsonElement created = Structured(await mcp.CallToolAsync("create_template",
            new Dictionary<string, object?> { ["name"] = "Bienvenida", ["subject"] = "Hola {{ contact.first_name }}", ["html"] = Html }, cancellationToken: Ct));
        string id = created.GetProperty("id").GetString()!;
        JsonElement updated = Structured(await mcp.CallToolAsync("update_template", new Dictionary<string, object?>
        {
            ["templateId"] = id, ["revision"] = 1, ["name"] = "Bienvenida", ["subject"] = "Hola {{ contact.first_name }}",
            ["html"] = Html + "<p>{{ tenant.name }}</p>",
        }, cancellationToken: Ct));
        int revision = updated.GetProperty("revision").GetInt32();

        JsonElement preview = Structured(await mcp.CallToolAsync("render_template_preview",
            new Dictionary<string, object?> { ["templateId"] = id }, cancellationToken: Ct));
        preview.GetProperty("html").GetString().ShouldBe("<p>Hola Ana</p><a href=\"#\">Salir</a><p>Acme</p>");

        // El mismo caso de uso por REST y por MCP devuelve el mismo documento.
        JsonElement viaMcp = Structured(await mcp.CallToolAsync("get_template",
            new Dictionary<string, object?> { ["templateId"] = id }, cancellationToken: Ct));
        JsonElement viaRest = await admin.Client.GetFromJsonAsync<JsonElement>($"/api/v1/templates/{id}", Ct);
        JsonElement.DeepEquals(viaMcp, viaRest).ShouldBeTrue();

        var publish = new Dictionary<string, object?> { ["templateId"] = id, ["revision"] = revision };
        CallToolResult declined = await mcp.CallToolAsync("publish_template", publish, cancellationToken: Ct);
        declined.IsError.ShouldBe(true);
        (await admin.Client.GetFromJsonAsync<JsonElement>($"/api/v1/templates/{id}", Ct)).GetProperty("published").ValueKind
            .ShouldBe(JsonValueKind.Null);

        accept = true;
        JsonElement published = Structured(await mcp.CallToolAsync("publish_template", publish, cancellationToken: Ct));
        published.GetProperty("number").GetInt32().ShouldBe(1);

        ReadResourceResult resource = await mcp.ReadResourceAsync($"template://{id}", cancellationToken: Ct);
        using JsonDocument document = JsonDocument.Parse(((TextResourceContents)resource.Contents.Single()).Text);
        document.RootElement.GetProperty("html").GetString().ShouldBe(Html + "<p>{{ tenant.name }}</p>");
        document.RootElement.GetProperty("variables").EnumerateArray().Select(v => v.GetString())
            .ShouldBe(["contact.first_name", "tenant.name", "unsubscribe_url"], ignoreOrder: true);

        GetPromptResult prompt = await mcp.GetPromptAsync("draft_template",
            new Dictionary<string, object?> { ["goal"] = "Dar la bienvenida" }, cancellationToken: Ct);
        ((TextContentBlock)prompt.Messages.Single().Content).Text.ShouldContain("{{ unsubscribe_url }}");
    }

    [Fact]
    public async Task Writer_GetsReadableErrorsForInvalidContentAndMissingResources()
    {
        Member admin = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Admin);
        await using McpClient mcp = await ConnectAsync(await IssueKeyAsync(admin.Client, TemplatesPermissions.Read, TemplatesPermissions.Write));

        CallToolResult invalid = await mcp.CallToolAsync("create_template",
            new Dictionary<string, object?> { ["name"] = "Rota", ["subject"] = "Hola", ["html"] = "<p>\n{% if %}</p>" }, cancellationToken: Ct);

        invalid.IsError.ShouldBe(true);
        ((TextContentBlock)invalid.Content.Single()).Text.ShouldStartWith("html: HTML, línea 2, columna");
        await Should.ThrowAsync<McpProtocolException>(() => mcp.ReadResourceAsync($"template://{Guid.NewGuid()}", cancellationToken: Ct).AsTask());
    }

    [Fact]
    public async Task Reader_OnlySeesReadOperations()
    {
        Member admin = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Admin);
        await using McpClient mcp = await ConnectAsync(await IssueKeyAsync(admin.Client, TemplatesPermissions.Read));

        (await mcp.ListToolsAsync(cancellationToken: Ct)).Select(t => t.Name)
            .ShouldBe(["list_templates", "get_template", "render_template_preview"], ignoreOrder: true);
        (await mcp.ListPromptsAsync(cancellationToken: Ct)).ShouldBeEmpty();
        (await mcp.ListResourceTemplatesAsync(cancellationToken: Ct)).Select(t => t.UriTemplate).ShouldBe(["template://{id}"]);
        McpProtocolException denied = await Should.ThrowAsync<McpProtocolException>(() => mcp.CallToolAsync("create_template",
            new Dictionary<string, object?> { ["name"] = "X", ["subject"] = "X", ["html"] = "X" }, cancellationToken: Ct).AsTask());
        denied.Message.ShouldContain("Access forbidden");
        JsonElement list = Structured(await mcp.CallToolAsync("list_templates", cancellationToken: Ct));
        list.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    private static JsonElement Structured(CallToolResult result)
    {
        result.IsError.ShouldNotBe(true, result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text);
        return result.StructuredContent!.Value;
    }

    private static async Task<string> IssueKeyAsync(HttpClient admin, params string[] permissions)
    {
        HttpResponseMessage response = await admin.PostAsJsonAsync(
            "/api/v1/identity/api-keys", new CreateApiKey.Request("Agente", permissions, null), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreateApiKey.Response>(Ct))!.Secret;
    }

    private async Task<McpClient> ConnectAsync(string key, Func<bool>? accept = null)
    {
        HttpClient client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", key);
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(client.BaseAddress!, "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
        }, client, ownsHttpClient: true);
        var options = new McpClientOptions
        {
            Handlers = new McpClientHandlers
            {
                ElicitationHandler = (_, _) => ValueTask.FromResult(accept?.Invoke() == true
                    ? new ElicitResult { Action = "accept", Content = new Dictionary<string, JsonElement> { ["confirm"] = JsonSerializer.SerializeToElement(true) } }
                    : new ElicitResult { Action = "decline" }),
            },
        };
        return await McpClient.CreateAsync(transport, options, cancellationToken: Ct);
    }
}

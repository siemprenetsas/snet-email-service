using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using Core.Modules.Identity;
using Core.Modules.Templates;
using Core.Modules.Templates.Contracts;
using Core.Shared;

using IntegrationTests.Infrastructure;

using Microsoft.Extensions.DependencyInjection;

namespace IntegrationTests.Modules.Templates;

// ITemplatesApi es el contrato que usará el envío (F4): siempre dentro del tenant del contexto.
public sealed class TemplatesApiTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Templates = "/api/v1/templates";
    private const string Sample = """
        {"contact":{"email":"luis@example.com","first_name":"Luis","last_name":"<Gómez>"},
         "custom":{"order":"A-1","items":[{"name":"Café"},{"name":"Pan"}]},"unsubscribe_url":"https://u.example.com/x?a=1&b=2"}
        """;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Render_MatchesThePreviewWithTheSameData()
    {
        Guid tenant = await _data.TenantAsync("Acme");
        Member admin = await _data.MemberAsync(tenant, TenantRole.Admin);
        var request = new CreateTemplate.Request("Pedido", null, "Pedido {{ custom.order }} de {{ tenant.name }}",
            "<p>{{ contact.first_name }} {{ contact.last_name }}</p>{% for item in custom.items %}<li>{{ item.name }}</li>{% endfor %}" +
            "<a href=\"{{ unsubscribe_url }}\">Salir</a>",
            "Hola {{ contact.first_name }} {{ contact.last_name }}", Sample);
        Guid id = (await (await admin.Client.PostAsJsonAsync(Templates, request, Ct)).Content.ReadFromJsonAsync<CreateTemplate.Response>(Json, Ct))!.Id;
        (await admin.Client.PostAsJsonAsync($"{Templates}/{id}/publish", new PublishTemplate.Request(1), Ct)).EnsureSuccessStatusCode();
        TemplatePreview preview = (await (await admin.Client.PostAsJsonAsync($"{Templates}/{id}/preview",
            new RenderTemplatePreview.Request(null, null), Ct)).Content.ReadFromJsonAsync<TemplatePreview>(Json, Ct))!;

        await using AsyncServiceScope scope = ScopeFor(tenant);
        var api = scope.ServiceProvider.GetRequiredService<ITemplatesApi>();
        PublishedTemplate published = (await api.GetPublishedAsync(id, Ct)).Value;
        var model = new TemplateRenderModel(new TemplateContact("luis@example.com", "Luis", "<Gómez>"), "https://u.example.com/x?a=1&b=2",
            new JsonObject { ["order"] = "A-1", ["items"] = new JsonArray(new JsonObject { ["name"] = "Café" }, new JsonObject { ["name"] = "Pan" }) });
        RenderedTemplate rendered = (await api.RenderAsync(published.VersionId, model, Ct)).Value;

        published.Number.ShouldBe(1);
        published.Name.ShouldBe("Pedido");
        rendered.Subject.ShouldBe("Pedido A-1 de Acme");
        rendered.Html.ShouldBe("<p>Luis &lt;Gómez&gt;</p><li>Café</li><li>Pan</li><a href=\"https://u.example.com/x?a=1&amp;b=2\">Salir</a>");
        rendered.Text.ShouldBe("Hola Luis <Gómez>");
        rendered.ShouldBe(new RenderedTemplate(preview.Subject!, preview.Html!, preview.Text));

        // Un segundo render usa la versión compilada en caché con otros datos.
        RenderedTemplate other = (await api.RenderAsync(published.VersionId, new TemplateRenderModel(null, null, null), Ct)).Value;
        other.Subject.ShouldBe("Pedido  de Acme");
    }

    [Fact]
    public async Task Published_FailsForDraftsArchivedAndOtherTenants()
    {
        Guid acme = await _data.TenantAsync("Acme");
        Guid globex = await _data.TenantAsync("Globex");
        Member admin = await _data.MemberAsync(acme, TenantRole.Admin);
        var request = new CreateTemplate.Request("Aviso", null, "Aviso", "<p>Hola</p>", null, null);
        CreateTemplate.Response created = (await (await admin.Client.PostAsJsonAsync(Templates, request, Ct))
            .Content.ReadFromJsonAsync<CreateTemplate.Response>(Json, Ct))!;

        await using (AsyncServiceScope scope = ScopeFor(acme))
        {
            var api = scope.ServiceProvider.GetRequiredService<ITemplatesApi>();
            (await api.GetPublishedAsync(created.Id, Ct)).Error.Code.ShouldBe("templates.template.not_published");
            (await api.RenderAsync(created.DraftVersionId, new TemplateRenderModel(null, null, null), Ct)).Error.Code
                .ShouldBe("templates.version.not_found");
        }

        (await admin.Client.PostAsJsonAsync($"{Templates}/{created.Id}/publish", new PublishTemplate.Request(1), Ct)).EnsureSuccessStatusCode();
        await using (AsyncServiceScope scope = ScopeFor(globex))
        {
            var api = scope.ServiceProvider.GetRequiredService<ITemplatesApi>();
            (await api.GetPublishedAsync(created.Id, Ct)).Error.Code.ShouldBe("templates.template.not_found");
            (await api.RenderAsync(created.DraftVersionId, new TemplateRenderModel(null, null, null), Ct)).Error.Code
                .ShouldBe("templates.version.not_found");
        }

        (await admin.Client.PostAsync($"{Templates}/{created.Id}/archive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using (AsyncServiceScope scope = ScopeFor(acme))
        {
            var api = scope.ServiceProvider.GetRequiredService<ITemplatesApi>();
            (await api.GetPublishedAsync(created.Id, Ct)).Error.Code.ShouldBe("templates.template.archived");

            // Lo ya publicado se sigue pudiendo renderizar (envíos programados antes de archivar).
            (await api.RenderAsync(created.DraftVersionId, new TemplateRenderModel(null, null, null), Ct)).IsSuccess.ShouldBeTrue();
        }
    }

    private AsyncServiceScope ScopeFor(Guid tenantId)
    {
        AsyncServiceScope scope = Factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().Set(tenantId);
        return scope;
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

using Core.Modules.Identity;
using Core.Modules.Templates;

using IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace IntegrationTests.Modules.Templates;

public sealed class TemplatePreviewTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Templates = "/api/v1/templates";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task SavedPreview_UsesSampleDataAndEncodesContactValues()
    {
        Guid tenant = await _data.TenantAsync("Acme");
        Member editor = await _data.MemberAsync(tenant, TenantRole.Editor);
        Member viewer = await _data.MemberAsync(tenant, TenantRole.Viewer);
        var request = new CreateTemplate.Request(
            "Pedido", null, "Pedido {{ custom.order }}\n para {{ contact.first_name }}",
            "<p>{{ contact.first_name }} · {{ custom.order }} · {{ tenant.name }}</p><a href=\"{{ unsubscribe_url }}\">Salir</a>",
            "Hola {{ contact.first_name }}", """{"contact":{"first_name":"<b>Luis</b>"},"custom":{"order":"A-1"}}""");
        HttpResponseMessage created = await editor.Client.PostAsJsonAsync(Templates, request, Ct);
        Guid id = (await created.Content.ReadFromJsonAsync<CreateTemplate.Response>(Json, Ct))!.Id;

        TemplatePreview preview = await PreviewAsync(viewer.Client, $"{Templates}/{id}/preview", new RenderTemplatePreview.Request(null, null));

        preview.Html.ShouldBe("<p>&lt;b&gt;Luis&lt;/b&gt; · A-1 · Acme</p><a href=\"#\">Salir</a>");
        preview.Subject.ShouldBe("Pedido A-1  para <b>Luis</b>");
        preview.Text.ShouldBe("Hola <b>Luis</b>");

        // Datos enviados en la solicitud reemplazan los guardados; el contacto ficticio completa lo que falte.
        TemplatePreview custom = await PreviewAsync(viewer.Client, $"{Templates}/{id}/preview",
            new RenderTemplatePreview.Request(null, """{"custom":{"order":"B-2"}}"""));
        custom.Html!.ShouldStartWith("<p>Ana · B-2 · Acme</p>");
        (await viewer.Client.PostAsJsonAsync($"{Templates}/{id}/preview", new RenderTemplatePreview.Request(null, "[1]"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await viewer.Client.PostAsJsonAsync($"{Templates}/{id}/preview", new RenderTemplatePreview.Request(Guid.NewGuid(), null), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await viewer.Client.PostAsJsonAsync($"{Templates}/preview", new PreviewTemplateSource.Request("a", "b", null, null), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SourcePreview_AlwaysAnswersWithDiagnostics()
    {
        Member editor = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Editor);

        TemplatePreview broken = await PreviewAsync(editor.Client, $"{Templates}/preview",
            new PreviewTemplateSource.Request("Hola", "<p>\n{% if %}</p>", null, null));
        broken.Html.ShouldBeNull();
        TemplateDiagnostic syntax = broken.Diagnostics.Single(d => d.Code == TemplateDiagnosticCodes.Syntax);
        syntax.Part.ShouldBe(TemplatePart.Html);
        syntax.Line.ShouldBe(2);

        TemplatePreview badSample = await PreviewAsync(editor.Client, $"{Templates}/preview",
            new PreviewTemplateSource.Request("Hola", "<p>Hola</p>", null, "{ no es json"));
        badSample.Html.ShouldBeNull();
        badSample.Diagnostics.ShouldContain(d => d.Code == TemplateDiagnosticCodes.SampleData);

        TemplatePreview loop = await PreviewAsync(editor.Client, $"{Templates}/preview",
            new PreviewTemplateSource.Request("Hola", "{% for i in (1..100000) %}{% for j in (1..100000) %}x{% endfor %}{% endfor %}", null, null));
        loop.Html.ShouldBeNull();
        loop.Diagnostics.ShouldContain(d => d.Code == TemplateDiagnosticCodes.RenderFailed);

        TemplatePreview ok = await PreviewAsync(editor.Client, $"{Templates}/preview",
            new PreviewTemplateSource.Request("Hola", "<p>{{ contact.phone }}</p>", null, null));
        ok.Html.ShouldBe("<p></p>");
        ok.Diagnostics.ShouldContain(d => d.Code == TemplateDiagnosticCodes.UnknownVariable && d.Severity == DiagnosticSeverity.Warning);
    }

    [Fact]
    public async Task Preview_IsLimitedPerUser()
    {
        Member editor = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Editor);
        Member other = await _data.MemberAsync(await _data.TenantAsync("Globex"), TenantRole.Editor);
        await using var limited = Factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:TemplatePreview:PermitLimit", "2"));
        using HttpClient first = await LoginAsync(limited, editor.Email);
        using HttpClient second = await LoginAsync(limited, other.Email);
        var request = new PreviewTemplateSource.Request("Hola", "<p>Hola</p>", null, null);

        (await first.PostAsJsonAsync($"{Templates}/preview", request, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await first.PostAsJsonAsync($"{Templates}/preview", request, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        HttpResponseMessage rejected = await first.PostAsJsonAsync($"{Templates}/preview", request, Ct);
        await rejected.ShouldBeProblemAsync(HttpStatusCode.TooManyRequests, "common.rate_limited");
        rejected.Headers.RetryAfter.ShouldNotBeNull();
        (await second.PostAsJsonAsync($"{Templates}/preview", request, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static async Task<TemplatePreview> PreviewAsync(HttpClient client, string url, object request)
    {
        HttpResponseMessage response = await client.PostAsync(url, JsonContent.Create(request, request.GetType()), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<TemplatePreview>(Json, Ct))!;
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string email)
    {
        HttpClient client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/v1/identity/session", new Login.Request(email, TestData.Password), Ct)).EnsureSuccessStatusCode();
        return client;
    }
}

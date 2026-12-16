using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

using Core.Modules.Audit;
using Core.Modules.Identity;
using Core.Modules.Templates;
using Core.Modules.Templates.Contracts;
using Core.Shared.Pagination;

using IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IntegrationTests.Modules.Templates;

public sealed class TemplatesTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Templates = "/api/v1/templates";
    private const string Html = "<p>Hola {{ contact.first_name }}</p><a href=\"{{ unsubscribe_url }}\">Salir</a>";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Roles_EditorWritesAndViewerOnlyReads()
    {
        Guid tenant = await _data.TenantAsync();
        Member editor = await _data.MemberAsync(tenant, TenantRole.Editor);
        Member viewer = await _data.MemberAsync(tenant, TenantRole.Viewer);
        CreateTemplate.Response created = await CreateAsync(editor.Client);
        string item = $"{Templates}/{created.Id}";

        (await viewer.Client.GetAsync(Templates, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewer.Client.GetAsync(item, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewer.Client.GetAsync($"{item}/versions", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewer.Client.GetAsync($"{item}/versions/{created.DraftVersionId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewer.Client.PostAsJsonAsync(Templates, NewTemplate("Otra"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.PutAsJsonAsync(item, Edit(1, "<p>Nuevo</p>"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.PostAsJsonAsync($"{item}/publish", new PublishTemplate.Request(1), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.DeleteAsync($"{item}/draft?revision=1", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.PostAsJsonAsync($"{item}/versions/{created.DraftVersionId}/restore", new RestoreTemplateVersion.Request(1), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.PostAsync($"{item}/archive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.PostAsync($"{item}/unarchive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Client.GetAsync(Templates, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Lifecycle_VersionsArePublishedDiscardedAndRestored()
    {
        Guid tenant = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenant, TenantRole.Admin);
        CreateTemplate.Response created = await CreateAsync(admin.Client);
        string item = $"{Templates}/{created.Id}";
        created.Revision.ShouldBe(1);

        UpdateTemplate.Response saved = await UpdateAsync(admin.Client, created.Id, Edit(1, Html + "<p>v1</p>"));
        saved.DraftVersionId.ShouldBe(created.DraftVersionId);
        PublishTemplate.Response published = await PublishAsync(admin.Client, created.Id, saved.Revision);
        published.Number.ShouldBe(1);

        // Sin cambios de contenido no se crea un borrador; con cambios se crea el v2.
        UpdateTemplate.Response unchanged = await UpdateAsync(admin.Client, created.Id, Edit(published.Revision, Html + "<p>v1</p>"));
        unchanged.DraftVersionId.ShouldBeNull();
        unchanged.Revision.ShouldBe(published.Revision);
        UpdateTemplate.Response second = await UpdateAsync(admin.Client, created.Id, Edit(unchanged.Revision, Html + "<p>v2</p>"));
        second.DraftNumber.ShouldBe(2);

        HttpResponseMessage discard = await admin.Client.DeleteAsync($"{item}/draft?revision={second.Revision}", Ct);
        discard.StatusCode.ShouldBe(HttpStatusCode.OK);
        DiscardTemplateDraft.Response discarded = (await discard.Content.ReadFromJsonAsync<DiscardTemplateDraft.Response>(Ct))!;
        GetTemplate.Response template = (await admin.Client.GetFromJsonAsync<GetTemplate.Response>(item, Ct))!;
        template.Draft.ShouldBeNull();
        template.Published!.Number.ShouldBe(1);
        template.Published.PublishedByName.ShouldBe("Persona de prueba");

        // Los números no se reutilizan: restaurar la v1 crea el borrador v3 con su contenido.
        HttpResponseMessage restore = await admin.Client.PostAsJsonAsync(
            $"{item}/versions/{published.VersionId}/restore", new RestoreTemplateVersion.Request(discarded.Revision), Ct);
        restore.StatusCode.ShouldBe(HttpStatusCode.OK);
        RestoreTemplateVersion.Response restored = (await restore.Content.ReadFromJsonAsync<RestoreTemplateVersion.Response>(Ct))!;
        restored.DraftNumber.ShouldBe(3);
        GetTemplateVersion.Response draft = (await admin.Client.GetFromJsonAsync<GetTemplateVersion.Response>(
            $"{item}/versions/{restored.DraftVersionId}", Ct))!;
        draft.Html.ShouldBe(Html + "<p>v1</p>");
        draft.Status.ShouldBe("Draft");
        draft.Variables.ShouldBe(["contact.first_name", "unsubscribe_url"], ignoreOrder: true);

        CursorPage<ListTemplateVersions.Item> versions =
            (await admin.Client.GetFromJsonAsync<CursorPage<ListTemplateVersions.Item>>($"{item}/versions", Ct))!;
        versions.Items.Select(v => v.Number).ShouldBe([3, 1]);
        versions.Items.Single(v => v.Number == 1).IsCurrent.ShouldBeTrue();

        await using var db = Factory.CreateDbContext(tenant);
        List<AuditEntry> entries = await db.Set<AuditEntry>()
            .Where(a => a.EntityId == created.Id && a.Kind == AuditKind.Business).ToListAsync(Ct);
        entries.Select(a => a.Action).ShouldBe(
            ["templates.template.created", "templates.template.published", "templates.draft.discarded", "templates.version.restored"],
            ignoreOrder: true);
        using JsonDocument publication = JsonDocument.Parse(entries.Single(a => a.Action == "templates.template.published").Data!);
        publication.RootElement.GetProperty("contentHash").GetString()!.Length.ShouldBe(64);
        publication.RootElement.GetProperty("number").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Update_WithStaleRevisionOrDuplicateName_Returns409()
    {
        Member admin = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Admin);
        CreateTemplate.Response first = await CreateAsync(admin.Client, "Bienvenida");
        CreateTemplate.Response second = await CreateAsync(admin.Client, "Recordatorio");

        await (await admin.Client.PostAsJsonAsync(Templates, NewTemplate("Bienvenida"), Ct))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, "templates.template.name_taken");
        await (await admin.Client.PutAsJsonAsync($"{Templates}/{second.Id}", Edit(1, Html) with { Name = "Bienvenida" }, Ct))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, "templates.template.name_taken");

        await UpdateAsync(admin.Client, first.Id, Edit(1, Html + "<p>Cambio de Ana</p>"));
        await (await admin.Client.PutAsJsonAsync($"{Templates}/{first.Id}", Edit(1, Html + "<p>Cambio de Luis</p>"), Ct))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, "templates.template.stale");
        await (await admin.Client.PostAsJsonAsync($"{Templates}/{first.Id}/publish", new PublishTemplate.Request(1), Ct))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, "templates.template.stale");
    }

    [Fact]
    public async Task Save_WithInvalidSyntax_Returns400WithLineAndColumn()
    {
        Member admin = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Admin);

        HttpResponseMessage response = await admin.Client.PostAsJsonAsync(
            Templates, NewTemplate("Rota") with { Html = "<p>Hola</p>\n<p>{% if %}</p>" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ValidationProblemDetails problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct))!;
        problem.Errors["html"].Single().ShouldStartWith("HTML, línea 2, columna");
        problem.Errors.ShouldNotContainKey("subject");
    }

    [Fact]
    public async Task Publish_WithUnknownVariable_Returns400AndKeepsTheDraft()
    {
        Member admin = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Admin);

        HttpResponseMessage response = await admin.Client.PostAsJsonAsync(
            Templates, NewTemplate() with { Html = Html + "{{ contact.phone }}" }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreateTemplate.Response created = (await response.Content.ReadFromJsonAsync<CreateTemplate.Response>(Json, Ct))!;
        created.Diagnostics.ShouldContain(d => d.Code == TemplateDiagnosticCodes.UnknownVariable && d.Severity == DiagnosticSeverity.Warning);

        await (await admin.Client.PostAsJsonAsync($"{Templates}/{created.Id}/publish", new PublishTemplate.Request(1), Ct))
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, "templates.template.invalid");
        GetTemplate.Response template = (await admin.Client.GetFromJsonAsync<GetTemplate.Response>($"{Templates}/{created.Id}", Ct))!;
        template.Published.ShouldBeNull();
        template.Draft!.Id.ShouldBe(created.DraftVersionId);
    }

    [Fact]
    public async Task OtherTenant_CannotSeeOrChangeTheTemplate()
    {
        Member admin = await _data.MemberAsync(await _data.TenantAsync("Acme"), TenantRole.Admin);
        Member intruder = await _data.MemberAsync(await _data.TenantAsync("Globex"), TenantRole.Admin);
        CreateTemplate.Response created = await CreateAsync(admin.Client);
        string item = $"{Templates}/{created.Id}";

        (await intruder.Client.GetAsync(item, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await intruder.Client.GetAsync($"{item}/versions", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await intruder.Client.GetAsync($"{item}/versions/{created.DraftVersionId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await intruder.Client.PutAsJsonAsync(item, Edit(1, Html), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await intruder.Client.PostAsJsonAsync($"{item}/publish", new PublishTemplate.Request(1), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await intruder.Client.PostAsync($"{item}/archive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        CursorPage<ListTemplates.Item> list = (await intruder.Client.GetFromJsonAsync<CursorPage<ListTemplates.Item>>(Templates, Ct))!;
        list.Items.ShouldBeEmpty();

        // El nombre es único por tenant, no global.
        (await intruder.Client.PostAsJsonAsync(Templates, NewTemplate(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Archive_HidesTheTemplateAndBlocksEditingUntilUnarchived()
    {
        Member admin = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Admin);
        CreateTemplate.Response created = await CreateAsync(admin.Client, "Promo 50%");
        await CreateAsync(admin.Client, "Promo 5x");
        string item = $"{Templates}/{created.Id}";

        (await admin.Client.PostAsync($"{item}/archive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await (await admin.Client.PostAsync($"{item}/archive", null, Ct)).ShouldBeProblemAsync(HttpStatusCode.Conflict, "templates.template.archived");

        (await ListAsync(admin.Client, "")).Select(i => i.Name).ShouldBe(["Promo 5x"]);
        (await ListAsync(admin.Client, "?status=archived")).Select(i => i.Name).ShouldBe(["Promo 50%"]);
        (await ListAsync(admin.Client, "?status=all&q=50%25")).Select(i => i.Name).ShouldBe(["Promo 50%"]);
        (await admin.Client.GetAsync($"{Templates}?status=deleted", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        GetTemplate.Response archived = (await admin.Client.GetFromJsonAsync<GetTemplate.Response>(item, Ct))!;
        archived.Status.ShouldBe("Archived");
        await (await admin.Client.PutAsJsonAsync(item, Edit(archived.Revision, Html), Ct))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, "templates.template.archived");
        await (await admin.Client.PostAsJsonAsync($"{item}/publish", new PublishTemplate.Request(archived.Revision), Ct))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, "templates.template.archived");

        (await admin.Client.PostAsync($"{item}/unarchive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        GetTemplate.Response active = (await admin.Client.GetFromJsonAsync<GetTemplate.Response>(item, Ct))!;
        await PublishAsync(admin.Client, created.Id, active.Revision);

        await using var db = Factory.CreateDbContext();
        (await db.Set<AuditEntry>().CountAsync(
            a => a.EntityId == created.Id && (a.Action == "templates.template.archived" || a.Action == "templates.template.unarchived"), Ct))
            .ShouldBe(2);
    }

    [Fact]
    public async Task ApiKey_UsesTheSameEndpointsWithIdempotency()
    {
        Guid tenant = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenant, TenantRole.Admin);
        string writer = await IssueKeyAsync(admin.Client, TemplatesPermissions.Read, TemplatesPermissions.Write);
        string reader = await IssueKeyAsync(admin.Client, TemplatesPermissions.Read);

        using var request = new HttpRequestMessage(HttpMethod.Post, Templates) { Content = JsonContent.Create(NewTemplate()) };
        request.Headers.Authorization = new("Bearer", writer);
        (await Client.SendAsync(request, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        HttpResponseMessage first = await SendWithKeyAsync(writer, HttpMethod.Post, Templates, NewTemplate(), "crear-1");
        HttpResponseMessage replay = await SendWithKeyAsync(writer, HttpMethod.Post, Templates, NewTemplate(), "crear-1");
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        CreateTemplate.Response created = (await first.Content.ReadFromJsonAsync<CreateTemplate.Response>(Json, Ct))!;
        (await replay.Content.ReadFromJsonAsync<CreateTemplate.Response>(Json, Ct))!.Id.ShouldBe(created.Id);

        HttpResponseMessage publish = await SendWithKeyAsync(
            writer, HttpMethod.Post, $"{Templates}/{created.Id}/publish", new PublishTemplate.Request(1), "publicar-1");
        publish.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SendWithKeyAsync(reader, HttpMethod.Get, $"{Templates}/{created.Id}", null, null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SendWithKeyAsync(reader, HttpMethod.Post, Templates, NewTemplate("Otra"), "crear-2")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendWithKeyAsync(writer, HttpMethod.Post, $"{Templates}/{created.Id}/archive", null, null))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        await using var db = Factory.CreateDbContext(tenant);
        (await db.Set<Template>().CountAsync(Ct)).ShouldBe(1);
        (await db.Set<TemplateVersion>().SingleAsync(Ct)).Status.ShouldBe(TemplateVersionStatus.Published);
    }

    private static CreateTemplate.Request NewTemplate(string name = "Bienvenida") =>
        new(name, "Correo de bienvenida", "Hola {{ contact.first_name }}", Html, null, null);

    private static UpdateTemplate.Request Edit(int revision, string html) =>
        new(revision, "Bienvenida", "Correo de bienvenida", "Hola {{ contact.first_name }}", html, null, null);

    private static async Task<CreateTemplate.Response> CreateAsync(HttpClient client, string name = "Bienvenida")
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(Templates, NewTemplate(name), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<CreateTemplate.Response>(Json, Ct))!;
    }

    private static async Task<UpdateTemplate.Response> UpdateAsync(HttpClient client, Guid id, UpdateTemplate.Request request)
    {
        HttpResponseMessage response = await client.PutAsJsonAsync($"{Templates}/{id}", request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<UpdateTemplate.Response>(Json, Ct))!;
    }

    private static async Task<PublishTemplate.Response> PublishAsync(HttpClient client, Guid id, int revision)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync($"{Templates}/{id}/publish", new PublishTemplate.Request(revision), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PublishTemplate.Response>(Ct))!;
    }

    private static async Task<IReadOnlyList<ListTemplates.Item>> ListAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<CursorPage<ListTemplates.Item>>(Templates + query, Ct))!.Items;

    private static async Task<string> IssueKeyAsync(HttpClient admin, params string[] permissions)
    {
        HttpResponseMessage response = await admin.PostAsJsonAsync(
            "/api/v1/identity/api-keys", new CreateApiKey.Request("ERP", permissions, null), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<CreateApiKey.Response>(Ct))!.Secret;
    }

    private async Task<HttpResponseMessage> SendWithKeyAsync(string key, HttpMethod method, string url, object? body, string? idempotencyKey)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new("Bearer", key);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return await Client.SendAsync(request, Ct);
    }
}

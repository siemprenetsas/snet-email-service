using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;

using Core.Modules.Audit;
using Core.Modules.Identity;
using Core.Modules.Templates;
using Core.Shared.Pagination;

using IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace IntegrationTests.Modules.Templates;

public sealed class TemplateAssetsTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Assets = "/api/v1/templates/assets";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[92]];
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Upload_StoresTheImageAndServesItFromTheCdnPath()
    {
        Guid tenant = await _data.TenantAsync();
        Member editor = await _data.MemberAsync(tenant, TenantRole.Editor);

        HttpResponseMessage response = await editor.Client.PostAsync(Assets, Image(Png, "../../Logo empresa.png", "image/png"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        UploadTemplateAsset.Response asset = (await response.Content.ReadFromJsonAsync<UploadTemplateAsset.Response>(Ct))!;
        asset.Url.ShouldMatch(@"^https://localhost/media/templates/2026/01/[0-9a-f]{32}\.png$");
        asset.FileName.ShouldBe("Logo empresa.png");
        asset.ContentType.ShouldBe("image/png");
        asset.Size.ShouldBe(Png.Length);

        HttpResponseMessage media = await Client.GetAsync(new Uri(asset.Url).AbsolutePath, Ct);
        media.StatusCode.ShouldBe(HttpStatusCode.OK);
        media.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        media.Headers.CacheControl!.ToString().ShouldBe("public, max-age=31536000, immutable");
        media.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        media.Headers.GetValues("Content-Security-Policy").Single().ShouldBe("default-src 'none'; sandbox");
        (await media.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Png);
        (await Client.GetAsync("/media/templates/2026/01/../../../appsettings.json", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await using var db = Factory.CreateDbContext(tenant);
        (await db.Set<AuditEntry>().CountAsync(a => a.Action == "templates.asset.uploaded" && a.EntityId == asset.Id, Ct)).ShouldBe(1);
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>", "logo.png", "image/png")]
    [InlineData("<html><body>hola</body></html>", "pagina.gif", "image/gif")]
    [InlineData("RIFF....AVI LIST", "video.webp", "image/webp")]
    public async Task Upload_RejectsFilesThatAreNotImages(string content, string fileName, string contentType)
    {
        Member editor = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Editor);

        HttpResponseMessage response = await editor.Client.PostAsync(Assets, Image(Encoding.UTF8.GetBytes(content), fileName, contentType), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "templates.asset.unsupported_type");
    }

    [Fact]
    public async Task Upload_EnforcesSizeAndTenantQuota()
    {
        Member editor = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Editor);
        await using var limited = Factory.WithWebHostBuilder(b => b
            .UseSetting("Templates:Assets:MaxFileBytes", "150")
            .UseSetting("Templates:Assets:TenantQuotaBytes", "250"));
        using HttpClient client = await LoginAsync(limited, editor.Email);
        byte[] big = [.. Png, .. new byte[100]];

        await (await client.PostAsync(Assets, Image(big, "grande.png", "image/png"), Ct))
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, "templates.asset.too_large");
        (await client.PostAsync(Assets, Image(Png, "uno.png", "image/png"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await client.PostAsync(Assets, Image(Png, "dos.png", "image/png"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        await (await client.PostAsync(Assets, Image(Png, "tres.png", "image/png"), Ct))
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, "templates.asset.quota_exceeded");
    }

    [Fact]
    public async Task Library_IsPerTenantAndArchivingKeepsTheFilePublished()
    {
        Guid tenant = await _data.TenantAsync("Acme");
        Member editor = await _data.MemberAsync(tenant, TenantRole.Editor);
        Member viewer = await _data.MemberAsync(tenant, TenantRole.Viewer);
        Member intruder = await _data.MemberAsync(await _data.TenantAsync("Globex"), TenantRole.Admin);
        UploadTemplateAsset.Response asset = (await (await editor.Client.PostAsync(Assets, Image(Png, "logo.png", "image/png"), Ct))
            .Content.ReadFromJsonAsync<UploadTemplateAsset.Response>(Ct))!;

        (await viewer.Client.GetFromJsonAsync<CursorPage<ListTemplateAssets.Item>>(Assets, Ct))!.Items.Single().Id.ShouldBe(asset.Id);
        (await viewer.Client.PostAsync(Assets, Image(Png, "otro.png", "image/png"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.Client.DeleteAsync($"{Assets}/{asset.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await intruder.Client.GetFromJsonAsync<CursorPage<ListTemplateAssets.Item>>(Assets, Ct))!.Items.ShouldBeEmpty();
        await (await intruder.Client.DeleteAsync($"{Assets}/{asset.Id}", Ct)).ShouldBeProblemAsync(HttpStatusCode.NotFound, "templates.asset.not_found");

        (await editor.Client.DeleteAsync($"{Assets}/{asset.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await editor.Client.GetFromJsonAsync<CursorPage<ListTemplateAssets.Item>>(Assets, Ct))!.Items.ShouldBeEmpty();
        (await Client.GetAsync(new Uri(asset.Url).AbsolutePath, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await using var db = Factory.CreateDbContext(tenant);
        (await db.Set<AuditEntry>().CountAsync(a => a.Action == "templates.asset.archived" && a.EntityId == asset.Id, Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task Upload_FromAnotherSite_IsRejected()
    {
        Member editor = await _data.MemberAsync(await _data.TenantAsync(), TenantRole.Editor);
        using var request = new HttpRequestMessage(HttpMethod.Post, Assets) { Content = Image(Png, "logo.png", "image/png") };
        request.Headers.Add("Sec-Fetch-Site", "cross-site");

        await (await editor.Client.SendAsync(request, Ct)).ShouldBeProblemAsync(HttpStatusCode.Forbidden, "common.csrf_rejected");
    }

    private static MultipartFormDataContent Image(byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", fileName } };
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string email)
    {
        HttpClient client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/v1/identity/session", new Login.Request(email, TestData.Password), Ct)).EnsureSuccessStatusCode();
        return client;
    }
}

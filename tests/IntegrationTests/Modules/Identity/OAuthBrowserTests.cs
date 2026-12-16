using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using Core.Infrastructure.Auth;
using Core.Modules.Identity;

using IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace IntegrationTests.Modules.Identity;

public sealed class OAuthBrowserTests(ApiFactory factory) : IntegrationTest(factory)
{
    private sealed class LocalClient : IClientMetadataResolver
    {
        internal string Callback { get; set; } = null!;

        public Task<ClientMetadata> ResolveAsync(string id, CancellationToken ct) =>
            Task.FromResult(new ClientMetadata(id, "Agente", [Callback], true));
    }

    public static bool RunBrowser => Environment.GetEnvironmentVariable("E2E_OAUTH") == "1";

    [Fact(SkipUnless = nameof(RunBrowser), Skip = "Requiere el build de Web y Chromium de Playwright (E2E_OAUTH=1).")]
    public async Task Browser_ChoosesTenantDeniesAuthorizesAndRevokes()
    {
        var data = new TestData(Factory);
        await data.UserAsync("root@example.test", PlatformRole.SuperAdmin);
        var user = await data.UserAsync("oauth-browser@example.test");
        await data.MembershipAsync(await data.TenantAsync("Empresa A"), user, TenantRole.Admin);
        await data.MembershipAsync(await data.TenantAsync("Empresa B"), user, TenantRole.Viewer);
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var now = TimeProvider.System.GetUtcNow();
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        using var temporary = request.CreateSelfSigned(now.AddMinutes(-1), now.AddHours(1));
        using var certificate = X509CertificateLoader.LoadPkcs12(temporary.Export(X509ContentType.Pkcs12), null);
        var client = new LocalClient();
        await using var server = Factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddSingleton<IClientMetadataResolver>(client)));
        server.UseKestrel(o => o.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(certificate)));
        var origin = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        client.Callback = origin + "/callback";
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync(new() { BaseURL = origin, IgnoreHTTPSErrors = true });
        page.SetDefaultTimeout(10000);
        string verifier = SecureTokens.Generate();
        string challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var url = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = "https://agent.example/client.json",
            ["redirect_uri"] = client.Callback,
            ["response_type"] = "code",
            ["resource"] = "https://localhost:7450/mcp",
            ["scope"] = "mcp:read offline_access",
            ["state"] = "browser-test",
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = challenge,
        });

        string callback = client.Callback + "**";
        await page.GotoAsync(url);
        await page.GetByLabel("Correo").FillAsync("oauth-browser@example.test");
        await page.GetByLabel("Contraseña").FillAsync(TestData.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Iniciar sesión" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Entrar a Empresa B" }).ClickAsync();
        await page.GetByText("agent.example", new() { Exact = true }).WaitForAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Rechazar" }).ClickAsync();
        await page.WaitForURLAsync(callback);
        QueryHelpers.ParseQuery(new Uri(page.Url).Query)["error"].ToString().ShouldBe("access_denied");
        await page.GotoAsync(url);
        await page.GetByRole(AriaRole.Button, new() { Name = "Autorizar acceso" }).ClickAsync();
        await page.WaitForURLAsync(callback);
        QueryHelpers.ParseQuery(new Uri(page.Url).Query).ContainsKey("code").ShouldBeTrue();
        await page.GotoAsync("/settings/connections");
        await page.GetByText("agent.example", new() { Exact = true }).WaitForAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Revocar", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Revocar acceso" }).ClickAsync();
        await page.GetByText("No hay agentes autorizados.").WaitForAsync();
    }
}
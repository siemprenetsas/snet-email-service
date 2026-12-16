using System.Net;
using System.Net.Http.Json;
using Core.Modules.Identity;
using IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace IntegrationTests.Security;

public sealed class SecurityTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Responses_IncludeSecurityHeaders()
    {
        var response = await Client.GetAsync("/api/v1/identity/session", Ct);

        response.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        response.Headers.GetValues("Referrer-Policy").ShouldContain("strict-origin-when-cross-origin");
        response.Headers.GetValues("X-Frame-Options").ShouldContain("DENY");
        response.Headers.GetValues("Permissions-Policy").ShouldNotBeEmpty();
        string csp = response.Headers.GetValues("Content-Security-Policy").Single();
        csp.ShouldContain("frame-ancestors 'none'");
        csp.ShouldContain("script-src 'self'");

        // Vista previa de plantillas: imágenes del CDN (https) y del almacén local; los scripts siguen cerrados.
        csp.ShouldContain("img-src 'self' data: https: https://localhost;");
    }

    [Fact]
    public async Task Login_IssuesAnHttpOnlySecureLaxCookie()
    {
        await new TestData(Factory).UserAsync("cookie@example.com");

        var response = await Client.PostAsJsonAsync(
            "/api/v1/identity/session", new Login.Request("cookie@example.com", TestData.Password), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        string cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("email_session=", StringComparison.Ordinal));
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("samesite=lax", Case.Insensitive);
    }

    [Fact]
    public async Task CrossSitePost_IsRejected()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/identity/session")
        {
            Content = JsonContent.Create(new Login.Request("a@example.com", "x")),
        };
        request.Headers.Add("Sec-Fetch-Site", "cross-site");
        request.Headers.Add("Origin", "https://evil.example.com");

        var response = await Client.SendAsync(request, Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "common.csrf_rejected");
    }

    [Fact]
    public async Task SameOriginPost_IsAllowed()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/identity/session")
        {
            Content = JsonContent.Create(new Login.Request("a@example.com", "x")),
        };
        request.Headers.Add("Sec-Fetch-Site", "same-origin");

        var response = await Client.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, "llega al caso de uso (credenciales inválidas)");
    }

    [Fact]
    public async Task AuditPartitions_ExistForTheComingMonths()
    {
        await using var db = Factory.CreateDbContext();
        int partitions = await db.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_inherits WHERE inhparent = 'audit_entries'::regclass")
            .SingleAsync(Ct);

        partitions.ShouldBeGreaterThanOrEqualTo(5, "DEFAULT + mes actual + 3 meses");
    }

    [Fact]
    public async Task Login_BeyondTheLimit_Returns429()
    {
        await using var limited = Factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:Auth:PermitLimit", "2"));
        using HttpClient client = limited.CreateClient();
        var request = new Login.Request("a@example.com", "x");

        await client.PostAsJsonAsync("/api/v1/identity/session", request, Ct);
        await client.PostAsJsonAsync("/api/v1/identity/session", request, Ct);
        var third = await client.PostAsJsonAsync("/api/v1/identity/session", request, Ct);

        await third.ShouldBeProblemAsync(HttpStatusCode.TooManyRequests, "common.rate_limited");
    }
}

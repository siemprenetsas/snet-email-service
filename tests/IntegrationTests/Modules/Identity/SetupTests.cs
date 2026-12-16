using System.Net;
using System.Net.Http.Json;
using Core.Modules.Identity;
using Core.Modules.Identity.Sessions;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IntegrationTests.Modules.Identity;

public sealed class SetupTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Setup = "/api/v1/identity/setup";

    [Fact]
    public async Task Setup_WithValidCode_CreatesTheSuperAdminAndSignsIn()
    {
        string code = await RenewSetupCodeAsync();

        var response = await Client.PostAsJsonAsync(Setup, Request(code), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var session = await response.Content.ReadFromJsonAsync<SessionResponse>(Ct);
        session!.User!.IsPlatformAdmin.ShouldBeTrue();
        session.Permissions.ShouldContain("platform.tenants.create");
    }

    [Fact]
    public async Task Setup_WithWrongCode_Returns400()
    {
        await RenewSetupCodeAsync();

        var response = await Client.PostAsJsonAsync(Setup, Request("AAAAA-BBBBB-CCCCC-DDDDD"), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "identity.setup.code_invalid");
    }

    [Fact]
    public async Task Setup_WithExpiredCode_Returns400()
    {
        string code = await RenewSetupCodeAsync();
        Factory.Clock.Advance(SetupState.CodeLifetime + TimeSpan.FromMinutes(1));

        var response = await Client.PostAsJsonAsync(Setup, Request(code), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "identity.setup.code_invalid");
    }

    [Fact]
    public async Task Setup_SecondTime_Returns409()
    {
        string code = await RenewSetupCodeAsync();
        (await Client.PostAsJsonAsync(Setup, Request(code), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using HttpClient other = Factory.CreateClient();
        var response = await other.PostAsJsonAsync(Setup, Request(code, "otro@example.com"), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "identity.setup.already_completed");
    }

    [Fact]
    public async Task Setup_WithoutCode_Returns400ValidationProblem()
    {
        var response = await Client.PostAsJsonAsync(Setup, Request(""), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static CompleteSetup.Request Request(string code, string email = "root@example.com") =>
        new(code, email, "Administración", TestData.Password);

    // Lo mismo que hace el MigrationService al desplegar sin SuperAdmin.
    private async Task<string> RenewSetupCodeAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Core.Infrastructure.Persistence.AppDbContext>();
        SetupState? state = await db.Set<SetupState>().FirstOrDefaultAsync(Ct);
        if (state is null)
        {
            state = SetupState.Create();
            db.Add(state);
        }

        string code = state.Renew(Factory.Clock.GetUtcNow());
        await db.SaveChangesAsync(Ct);
        return code;
    }
}

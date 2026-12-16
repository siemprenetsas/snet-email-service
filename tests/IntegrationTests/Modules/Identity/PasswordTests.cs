using System.Net;
using System.Net.Http.Json;
using Core.Infrastructure.Email;
using Core.Modules.Identity;
using IntegrationTests.Infrastructure;

namespace IntegrationTests.Modules.Identity;

public sealed class PasswordTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string NewPassword = "Otra-Contrasena-456";
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Forgot_UnknownEmail_Returns202WithoutSendingEmail()
    {
        var response = await Client.PostAsJsonAsync("/api/v1/identity/password/forgot", new ForgotPassword.Request("nadie@example.com"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await Task.Delay(500, Ct);
        Factory.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ForgotAndReset_LetsTheUserSignInWithTheNewPassword()
    {
        await _data.UserAsync("olvido@example.com");

        (await Client.PostAsJsonAsync("/api/v1/identity/password/forgot", new ForgotPassword.Request("olvido@example.com"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Accepted);
        OutgoingEmail email = await Factory.Emails.WaitForAsync("olvido@example.com", Ct);
        var userId = Guid.Parse(FakeEmailSender.FragmentValue(email, "user"));
        string token = FakeEmailSender.FragmentValue(email, "token");

        var reset = await Client.PostAsJsonAsync("/api/v1/identity/password/reset", new ResetPassword.Request(userId, token, NewPassword), Ct);

        reset.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Client.PostAsJsonAsync("/api/v1/identity/session", new Login.Request("olvido@example.com", NewPassword), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var reused = await Client.PostAsJsonAsync("/api/v1/identity/password/reset", new ResetPassword.Request(userId, token, "Tercera-Contrasena-789"), Ct);
        await reused.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "identity.password.reset_token_invalid");
    }

    [Fact]
    public async Task Reset_WithShortPassword_Returns400()
    {
        var response = await Client.PostAsJsonAsync(
            "/api/v1/identity/password/reset", new ResetPassword.Request(Guid.NewGuid(), "token", "corta"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("newPassword");
    }

    [Fact]
    public async Task Change_WithWrongCurrentPassword_Returns400()
    {
        Guid tenantId = await _data.TenantAsync();
        Member member = await _data.MemberAsync(tenantId, TenantRole.Viewer);

        var response = await member.Client.PutAsJsonAsync(
            "/api/v1/identity/password", new ChangePassword.Request("incorrecta-123456", NewPassword), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "identity.password.current_incorrect");
    }

    [Fact]
    public async Task Change_KeepsTheCurrentSessionAndTheNewPasswordWorks()
    {
        Guid tenantId = await _data.TenantAsync();
        Member member = await _data.MemberAsync(tenantId, TenantRole.Admin);

        var response = await member.Client.PutAsJsonAsync(
            "/api/v1/identity/password", new ChangePassword.Request(TestData.Password, NewPassword), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await member.Client.GetAsync("/api/v1/identity/members", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Client.PostAsJsonAsync("/api/v1/identity/session", new Login.Request(member.Email, NewPassword), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}

using System.Net;
using System.Net.Http.Json;
using Core.Infrastructure.Email;
using Core.Modules.Identity;
using Core.Modules.Identity.Sessions;
using IntegrationTests.Infrastructure;
using JasperFx.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Wolverine;
using Wolverine.Tracking;

namespace IntegrationTests.Modules.Identity;

public sealed class InvitationsTests(ApiFactory factory) : IntegrationTest(factory)
{
    private const string Invitations = "/api/v1/identity/invitations";
    private readonly TestData _data = new(factory);

    [Fact]
    public async Task Invite_NewPerson_SendsEmailAndTheyJoinByCreatingAnAccount()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);

        var invited = await admin.Client.PostAsJsonAsync(Invitations, new InviteMember.Request("Nueva@Example.com", "Editor"), Ct);
        invited.StatusCode.ShouldBe(HttpStatusCode.Created);

        OutgoingEmail email = await Factory.Emails.WaitForAsync("nueva@example.com", Ct);
        string token = FakeEmailSender.FragmentValue(email, "token");

        var lookup = await Client.PostAsJsonAsync($"{Invitations}/lookup", new LookupInvitation.Request(token), Ct);
        var info = await lookup.Content.ReadFromJsonAsync<LookupInvitation.Response>(Ct);
        info!.TenantName.ShouldBe("Acme");
        info.AccountExists.ShouldBeFalse();
        info.Status.ShouldBe("Pending");

        var accepted = await Client.PostAsJsonAsync(
            $"{Invitations}/accept", new AcceptInvitation.Request(token, "Nueva Persona", TestData.Password), Ct);

        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var session = await accepted.Content.ReadFromJsonAsync<SessionResponse>(Ct);
        session!.Tenant!.Id.ShouldBe(tenantId);
        session.Tenant.Role.ShouldBe("Editor");
        var members = await admin.Client.GetFromJsonAsync<List<ListMembers.Item>>("/api/v1/identity/members", Ct);
        members!.ShouldContain(m => m.Email == "nueva@example.com" && m.Role == "Editor");
    }

    [Fact]
    public async Task Accept_ByExistingAccount_RequiresTheirSession()
    {
        Guid acme = await _data.TenantAsync("Acme");
        Guid globex = await _data.TenantAsync("Globex");
        Member admin = await _data.MemberAsync(acme, TenantRole.Admin);
        Member existing = await _data.MemberAsync(globex, TenantRole.Viewer, "existente@example.com");
        await admin.Client.PostAsJsonAsync(Invitations, new InviteMember.Request("existente@example.com", "Viewer"), Ct);
        string token = FakeEmailSender.FragmentValue(await Factory.Emails.WaitForAsync("existente@example.com", Ct), "token");

        var anonymous = await Client.PostAsJsonAsync($"{Invitations}/accept", new AcceptInvitation.Request(token, null, null), Ct);
        await anonymous.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "identity.invitation.login_required");

        var accepted = await existing.Client.PostAsJsonAsync($"{Invitations}/accept", new AcceptInvitation.Request(token, null, null), Ct);

        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var session = await accepted.Content.ReadFromJsonAsync<SessionResponse>(Ct);
        session!.Tenant!.Id.ShouldBe(acme);
        session.Memberships.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Accept_Twice_Returns409()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);
        await admin.Client.PostAsJsonAsync(Invitations, new InviteMember.Request("dos@example.com", "Viewer"), Ct);
        string token = FakeEmailSender.FragmentValue(await Factory.Emails.WaitForAsync("dos@example.com", Ct), "token");
        (await Client.PostAsJsonAsync($"{Invitations}/accept", new AcceptInvitation.Request(token, "Dos", TestData.Password), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        using HttpClient other = Factory.CreateClient();
        var again = await other.PostAsJsonAsync($"{Invitations}/accept", new AcceptInvitation.Request(token, "Dos", TestData.Password), Ct);

        again.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, "la cuenta ya existe: se exige su sesión");
    }

    [Fact]
    public async Task Accept_WithUnknownToken_Returns404()
    {
        var response = await Client.PostAsJsonAsync($"{Invitations}/accept", new AcceptInvitation.Request("no-existe", "X", TestData.Password), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "identity.invitation.not_found");
    }

    [Fact]
    public async Task Accept_ExpiredInvitation_Returns409()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);
        await admin.Client.PostAsJsonAsync(Invitations, new InviteMember.Request("tarde@example.com", "Viewer"), Ct);
        string token = FakeEmailSender.FragmentValue(await Factory.Emails.WaitForAsync("tarde@example.com", Ct), "token");
        Factory.Clock.Advance(Invitation.Lifetime + TimeSpan.FromMinutes(1));

        var response = await Client.PostAsJsonAsync($"{Invitations}/accept", new AcceptInvitation.Request(token, "Tarde", TestData.Password), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "identity.invitation.not_pending");
    }

    [Fact]
    public async Task Invite_WhenPendingInvitationExists_Returns409()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);
        await admin.Client.PostAsJsonAsync(Invitations, new InviteMember.Request("rep@example.com", "Viewer"), Ct);

        var response = await admin.Client.PostAsJsonAsync(Invitations, new InviteMember.Request("rep@example.com", "Viewer"), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "identity.invitation.already_invited");
    }

    [Fact]
    public async Task Invite_ExistingMember_Returns409()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);

        var response = await admin.Client.PostAsJsonAsync(Invitations, new InviteMember.Request(admin.Email, "Viewer"), Ct);

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "identity.membership.already_member");
    }

    [Fact]
    public async Task Revoke_InvitationOfAnotherTenant_Returns404()
    {
        Guid acme = await _data.TenantAsync("Acme");
        Guid globex = await _data.TenantAsync("Globex");
        Member acmeAdmin = await _data.MemberAsync(acme, TenantRole.Admin);
        Member globexAdmin = await _data.MemberAsync(globex, TenantRole.Admin);
        var created = await globexAdmin.Client.PostAsJsonAsync(Invitations, new InviteMember.Request("g@example.com", "Viewer"), Ct);
        var invitation = await created.Content.ReadFromJsonAsync<InviteMember.Response>(Ct);

        var response = await acmeAdmin.Client.DeleteAsync($"{Invitations}/{invitation!.Id}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // El mensaje publicado lleva el tenant de la sesión en el envelope: el Worker lo restablece.
    [Fact]
    public async Task Invite_PublishesTheEmailWithTheTenantInTheEnvelope()
    {
        Guid tenantId = await _data.TenantAsync();
        Member admin = await _data.MemberAsync(tenantId, TenantRole.Admin);
        IHost host = Factory.Services.GetRequiredService<IHost>();

        var tracked = await host.TrackActivity()
            .IncludeExternalTransports()
            .Timeout(30.Seconds())
            .ExecuteAndWaitAsync((Func<IMessageContext, Task>)(_ =>
                admin.Client.PostAsJsonAsync(Invitations, new InviteMember.Request("sobre@example.com", "Viewer"), Ct)));

        tracked.Executed.Envelopes()
            .ShouldContain(e => e.Message is SendSystemEmail && e.TenantId == tenantId.ToString());
    }
}

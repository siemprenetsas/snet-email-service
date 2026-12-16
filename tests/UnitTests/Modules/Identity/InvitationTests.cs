using Core.Modules.Identity;

namespace UnitTests.Modules.Identity;

public sealed class InvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static (Invitation Invitation, string Token) Create() =>
        Invitation.Create(Guid.CreateVersion7(), "  Ana@Ejemplo.COM ", TenantRole.Editor, Now);

    [Fact]
    public void Create_NormalizesEmailAndStoresOnlyTheTokenHash()
    {
        var (invitation, token) = Create();

        invitation.Email.ShouldBe("ana@ejemplo.com");
        invitation.Role.ShouldBe(TenantRole.Editor);
        invitation.ExpiresAt.ShouldBe(Now.Add(Invitation.Lifetime));
        invitation.TokenHash.ShouldNotBe(token);
        invitation.TokenHash.ShouldBe(SecureTokens.Hash(token));
        invitation.StatusAt(Now).ShouldBe(InvitationStatus.Pending);
    }

    [Fact]
    public void Accept_WhenPending_MarksAccepted()
    {
        var (invitation, _) = Create();

        var result = invitation.Accept(Now.AddDays(1));

        result.IsSuccess.ShouldBeTrue();
        invitation.AcceptedAt.ShouldBe(Now.AddDays(1));
        invitation.StatusAt(Now.AddDays(2)).ShouldBe(InvitationStatus.Accepted);
    }

    [Fact]
    public void Accept_WhenExpired_ReturnsNotPending()
    {
        var (invitation, _) = Create();

        var result = invitation.Accept(Now.Add(Invitation.Lifetime));

        result.Error.ShouldBe(IdentityErrors.InvitationNotPending);
        invitation.StatusAt(Now.Add(Invitation.Lifetime)).ShouldBe(InvitationStatus.Expired);
        invitation.AcceptedAt.ShouldBeNull();
    }

    [Fact]
    public void Accept_WhenRevoked_ReturnsNotPending()
    {
        var (invitation, _) = Create();
        invitation.Revoke(Now);

        invitation.Accept(Now.AddMinutes(1)).Error.ShouldBe(IdentityErrors.InvitationNotPending);
        invitation.StatusAt(Now.AddMinutes(1)).ShouldBe(InvitationStatus.Revoked);
    }

    [Fact]
    public void Accept_Twice_ReturnsNotPending()
    {
        var (invitation, _) = Create();
        invitation.Accept(Now);

        invitation.Accept(Now.AddMinutes(1)).Error.ShouldBe(IdentityErrors.InvitationNotPending);
        invitation.AcceptedAt.ShouldBe(Now);
    }

    [Fact]
    public void Revoke_WhenAccepted_ReturnsNotPending()
    {
        var (invitation, _) = Create();
        invitation.Accept(Now);

        invitation.Revoke(Now.AddMinutes(1)).Error.ShouldBe(IdentityErrors.InvitationNotPending);
        invitation.RevokedAt.ShouldBeNull();
    }
}

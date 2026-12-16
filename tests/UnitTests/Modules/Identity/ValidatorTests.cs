using Core.Modules.Identity;

namespace UnitTests.Modules.Identity;

public sealed class ValidatorTests
{
    private const string Password = "Contrasena-Segura-123";

    [Fact]
    public void InviteMember_WithValidData_IsValid() =>
        new InviteMember.Validator().Validate(new InviteMember.Request("ana@ejemplo.com", "Editor")).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData("editor")]
    [InlineData("SuperAdmin")]
    [InlineData("")]
    public void InviteMember_WithUnknownRole_FailsOnRole(string role)
    {
        var result = new InviteMember.Validator().Validate(new InviteMember.Request("ana@ejemplo.com", role));

        result.Errors.ShouldContain(e => e.PropertyName == nameof(InviteMember.Request.Role));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-es-correo")]
    public void InviteMember_WithInvalidEmail_FailsOnEmail(string email)
    {
        var result = new InviteMember.Validator().Validate(new InviteMember.Request(email, "Viewer"));

        result.Errors.ShouldContain(e => e.PropertyName == nameof(InviteMember.Request.Email));
    }

    [Fact]
    public void CompleteSetup_WithShortPassword_FailsOnPassword()
    {
        var request = new CompleteSetup.Request("ABCDE-FGHJK-MNPQR-STUVW", "admin@ejemplo.com", "Admin", "corta");

        var result = new CompleteSetup.Validator().Validate(request);

        result.Errors.ShouldContain(e => e.PropertyName == nameof(CompleteSetup.Request.Password));
    }

    [Fact]
    public void CompleteSetup_WithoutCode_FailsOnCode()
    {
        var request = new CompleteSetup.Request("", "admin@ejemplo.com", "Admin", Password);

        var result = new CompleteSetup.Validator().Validate(request);

        result.Errors.ShouldContain(e => e.PropertyName == nameof(CompleteSetup.Request.Code));
    }

    [Fact]
    public void AcceptInvitation_ForAnExistingUser_DoesNotRequirePassword() =>
        new AcceptInvitation.Validator().Validate(new AcceptInvitation.Request("token", null, null)).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData(StartImpersonation.MinMinutes - 1)]
    [InlineData(StartImpersonation.MaxMinutes + 1)]
    public void StartImpersonation_WithDurationOutOfRange_FailsOnDuration(int minutes)
    {
        var request = new StartImpersonation.Request(Guid.CreateVersion7(), "Soporte del ticket 123", minutes);

        var result = new StartImpersonation.Validator().Validate(request);

        result.Errors.ShouldContain(e => e.PropertyName == nameof(StartImpersonation.Request.DurationMinutes));
    }

    [Fact]
    public void StartImpersonation_WithShortReason_FailsOnReason()
    {
        var request = new StartImpersonation.Request(Guid.CreateVersion7(), "corto", 30);

        var result = new StartImpersonation.Validator().Validate(request);

        result.Errors.ShouldContain(e => e.PropertyName == nameof(StartImpersonation.Request.Reason));
    }
}

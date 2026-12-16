using Core.Modules.Identity;

namespace UnitTests.Modules.Identity;

public sealed class SetupStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Complete_WithTheIssuedCode_IgnoringCaseAndDashes_Completes()
    {
        var state = SetupState.Create();
        string code = state.Renew(Now);

        var result = state.Complete(code.Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant(), Now.AddHours(1));

        result.IsSuccess.ShouldBeTrue();
        state.CompletedAt.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void Complete_WithAWrongCode_ReturnsCodeInvalid()
    {
        var state = SetupState.Create();
        state.Renew(Now);

        state.Complete("AAAAA-AAAAA-AAAAA-AAAAA", Now).Error.ShouldBe(IdentityErrors.SetupCodeInvalid);
        state.CompletedAt.ShouldBeNull();
    }

    [Fact]
    public void Complete_AfterTheCodeExpires_ReturnsCodeInvalid()
    {
        var state = SetupState.Create();
        string code = state.Renew(Now);

        state.Complete(code, Now.Add(SetupState.CodeLifetime)).Error.ShouldBe(IdentityErrors.SetupCodeInvalid);
    }

    [Fact]
    public void Complete_Twice_ReturnsAlreadyCompleted()
    {
        var state = SetupState.Create();
        string code = state.Renew(Now);
        state.Complete(code, Now);

        state.Complete(code, Now.AddMinutes(1)).Error.ShouldBe(IdentityErrors.SetupAlreadyCompleted);
    }

    [Fact]
    public void Renew_InvalidatesThePreviousCode()
    {
        var state = SetupState.Create();
        string first = state.Renew(Now);
        string second = state.Renew(Now.AddMinutes(1));

        second.ShouldNotBe(first);
        state.Complete(first, Now.AddMinutes(2)).Error.ShouldBe(IdentityErrors.SetupCodeInvalid);
        state.Complete(second, Now.AddMinutes(2)).IsSuccess.ShouldBeTrue();
    }
}

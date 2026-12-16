using Core.Modules.Identity;

namespace UnitTests.Modules.Identity;

public sealed class SecureTokensTests
{
    [Fact]
    public void Generate_ReturnsDistinctUrlSafeTokens()
    {
        string first = SecureTokens.Generate();
        string second = SecureTokens.Generate();

        first.ShouldNotBe(second);
        first.Length.ShouldBe(43);
        first.ShouldAllBe(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');
    }

    [Fact]
    public void GenerateSetupCode_HasFourGroupsWithoutAmbiguousCharacters()
    {
        string code = SecureTokens.GenerateSetupCode();

        code.ShouldMatch("^[A-Z2-9]{5}(-[A-Z2-9]{5}){3}$");
        code.ShouldNotContain('0');
        code.ShouldNotContain('O');
        code.ShouldNotContain('1');
        code.ShouldNotContain('I');
        code.ShouldNotContain('L');
    }

    [Fact]
    public void Matches_ComparesAgainstTheHash()
    {
        string token = SecureTokens.Generate();
        string hash = SecureTokens.Hash(token);

        SecureTokens.Matches(token, hash).ShouldBeTrue();
        SecureTokens.Matches(SecureTokens.Generate(), hash).ShouldBeFalse();
    }

    [Theory]
    [InlineData("  Ana@Ejemplo.COM ", "ana@ejemplo.com")]
    [InlineData("", "")]
    public void NormalizeEmail_TrimsAndLowercases(string email, string expected) =>
        EmailAddresses.Normalize(email).ShouldBe(expected);
}

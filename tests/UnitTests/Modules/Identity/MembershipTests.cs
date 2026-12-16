using Core.Modules.Identity;

namespace UnitTests.Modules.Identity;

public sealed class MembershipTests
{
    private static Membership Create(TenantRole role) => Membership.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), role);

    [Fact]
    public void ChangeRole_OfTheLastAdmin_ReturnsLastAdmin()
    {
        var membership = Create(TenantRole.Admin);

        var result = membership.ChangeRole(TenantRole.Viewer, adminCount: 1);

        result.Error.ShouldBe(IdentityErrors.LastAdmin);
        membership.Role.ShouldBe(TenantRole.Admin);
    }

    [Fact]
    public void ChangeRole_OfAnAdminWithAnotherAdmin_ChangesTheRole()
    {
        var membership = Create(TenantRole.Admin);

        var result = membership.ChangeRole(TenantRole.Editor, adminCount: 2);

        result.IsSuccess.ShouldBeTrue();
        membership.Role.ShouldBe(TenantRole.Editor);
    }

    [Fact]
    public void ChangeRole_OfANonAdmin_IgnoresTheAdminCount()
    {
        var membership = Create(TenantRole.Viewer);

        var result = membership.ChangeRole(TenantRole.Admin, adminCount: 0);

        result.IsSuccess.ShouldBeTrue();
        membership.Role.ShouldBe(TenantRole.Admin);
    }

    [Fact]
    public void ChangeRole_OfTheLastAdminToAdmin_IsAllowed()
    {
        var membership = Create(TenantRole.Admin);

        membership.ChangeRole(TenantRole.Admin, adminCount: 1).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Admin", 1, false)]
    [InlineData("Admin", 2, true)]
    [InlineData("Editor", 1, true)]
    [InlineData("Viewer", 0, true)]
    public void EnsureCanBeRemoved_ProtectsTheLastAdmin(string role, int adminCount, bool allowed)
    {
        var result = Create(Enum.Parse<TenantRole>(role)).EnsureCanBeRemoved(adminCount);

        result.IsSuccess.ShouldBe(allowed);
        if (!allowed)
        {
            result.Error.ShouldBe(IdentityErrors.LastAdmin);
        }
    }
}

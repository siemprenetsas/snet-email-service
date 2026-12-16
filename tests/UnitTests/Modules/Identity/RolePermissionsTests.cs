using Core.Modules.Identity;
using Core.Modules.Identity.Contracts;
using Core.Modules.Tenants.Contracts;

namespace UnitTests.Modules.Identity;

public sealed class RolePermissionsTests
{
    [Fact]
    public void Admin_HasEveryMembersPermission() =>
        RolePermissions.For(TenantRole.Admin).ShouldBe(
            [IdentityPermissions.MembersRead, IdentityPermissions.MembersInvite, IdentityPermissions.MembersManage,
                IdentityPermissions.ApiKeysManage, IdentityPermissions.ConnectionsManage, IdentityPermissions.IntegrationRead],
            ignoreOrder: true);

    [Fact]
    public void Editor_CanOnlyReadMembers() =>
        RolePermissions.For(TenantRole.Editor).ShouldBe([IdentityPermissions.MembersRead, IdentityPermissions.ConnectionsManage, IdentityPermissions.IntegrationRead]);

    [Fact]
    public void Viewer_HasNoMembersPermission() =>
        RolePermissions.For(TenantRole.Viewer).ShouldBe([IdentityPermissions.ConnectionsManage, IdentityPermissions.IntegrationRead]);

    [Fact]
    public void TenantRoles_NeverGrantPlatformPermissions()
    {
        foreach (TenantRole role in Enum.GetValues<TenantRole>())
        {
            RolePermissions.For(role).ShouldNotContain(p => p.StartsWith("platform.", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void SuperAdmin_HasOnlyPlatformPermissions() =>
        RolePermissions.For(PlatformRole.SuperAdmin).ShouldBe(
            [TenantsPermissions.Read, TenantsPermissions.Create, IdentityPermissions.Impersonate],
            ignoreOrder: true);

    [Fact]
    public void RegularUser_HasNoPlatformPermissions() =>
        RolePermissions.For(PlatformRole.None).ShouldBeEmpty();
}
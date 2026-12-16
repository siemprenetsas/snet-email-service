using Core.Modules.Identity;
using Core.Modules.Identity.Contracts;
using Core.Modules.Templates.Contracts;
using Core.Modules.Tenants.Contracts;
using Core.Shared.Security;

namespace UnitTests.Modules.Identity;

public sealed class RolePermissionsTests
{
    [Fact]
    public void Admin_HasEveryMembersPermission() =>
        RolePermissions.For(TenantRole.Admin).ShouldBe(
            [IdentityPermissions.MembersRead, IdentityPermissions.MembersInvite, IdentityPermissions.MembersManage,
                IdentityPermissions.ApiKeysManage, IdentityPermissions.ConnectionsManage, IdentityPermissions.IntegrationRead,
                TemplatesPermissions.Read, TemplatesPermissions.Write],
            ignoreOrder: true);

    [Fact]
    public void Editor_CanOnlyReadMembers() =>
        RolePermissions.For(TenantRole.Editor).ShouldBe([IdentityPermissions.MembersRead, IdentityPermissions.ConnectionsManage,
            IdentityPermissions.IntegrationRead, TemplatesPermissions.Read, TemplatesPermissions.Write]);

    [Fact]
    public void Viewer_HasNoMembersPermission() =>
        RolePermissions.For(TenantRole.Viewer).ShouldBe([IdentityPermissions.ConnectionsManage, IdentityPermissions.IntegrationRead,
            TemplatesPermissions.Read]);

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

    [Fact]
    public void Integrations_OnlyReceivePermissionsEnabledByTheirScopes()
    {
        string[] admin = [.. RolePermissions.For(TenantRole.Admin)];

        IntegrationPermissions.Grant([IntegrationScopes.Read], admin)
            .ShouldBe([IdentityPermissions.IntegrationRead, TemplatesPermissions.Read], ignoreOrder: true);
        IntegrationPermissions.Grant([IntegrationScopes.Read, IntegrationScopes.Write], admin)
            .ShouldBe([IdentityPermissions.IntegrationRead, TemplatesPermissions.Read, TemplatesPermissions.Write], ignoreOrder: true);
        IntegrationPermissions.Grant([IntegrationScopes.Write], RolePermissions.For(TenantRole.Viewer)).ShouldBeEmpty();
        IntegrationPermissions.Grant([IntegrationScopes.Send], admin).ShouldBeEmpty();
    }

    [Fact]
    public void Integrations_NeverReceiveAdministrationPermissions()
    {
        IntegrationPermissions.IsDelegable(IdentityPermissions.ApiKeysManage).ShouldBeFalse();
        IntegrationPermissions.IsDelegable(IdentityPermissions.MembersManage).ShouldBeFalse();
        IntegrationPermissions.IsDelegable(IdentityPermissions.ConnectionsManage).ShouldBeFalse();
        IntegrationPermissions.Delegable.ShouldBe(
            [IdentityPermissions.IntegrationRead, TemplatesPermissions.Read, TemplatesPermissions.Write], ignoreOrder: true);
    }
}

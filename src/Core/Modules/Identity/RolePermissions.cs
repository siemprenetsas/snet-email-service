using Core.Modules.Identity.Contracts;
using Core.Modules.Templates.Contracts;
using Core.Modules.Tenants.Contracts;

namespace Core.Modules.Identity;

// Mapa rol → permisos (ver skill `authorization`). Agregar un permiso implica asignarlo aquí a los roles.
internal static class RolePermissions
{
    private static readonly Dictionary<TenantRole, string[]> Tenant = new()
    {
        [TenantRole.Admin] = [IdentityPermissions.MembersRead, IdentityPermissions.MembersInvite, IdentityPermissions.MembersManage,
                IdentityPermissions.ApiKeysManage, IdentityPermissions.ConnectionsManage, IdentityPermissions.IntegrationRead,
                TemplatesPermissions.Read, TemplatesPermissions.Write],
        [TenantRole.Editor] = [IdentityPermissions.MembersRead, IdentityPermissions.ConnectionsManage, IdentityPermissions.IntegrationRead,
                TemplatesPermissions.Read, TemplatesPermissions.Write],
        [TenantRole.Viewer] = [IdentityPermissions.ConnectionsManage, IdentityPermissions.IntegrationRead, TemplatesPermissions.Read],
    };

    private static readonly string[] SuperAdmin =
        [TenantsPermissions.Read, TenantsPermissions.Create, IdentityPermissions.Impersonate];

    public static IReadOnlyList<string> For(TenantRole role) => Tenant[role];

    public static IReadOnlyList<string> For(PlatformRole role) => role == PlatformRole.SuperAdmin ? SuperAdmin : [];
}
namespace Core.Modules.Identity.Contracts;

public static class IdentityPermissions
{
    // Tenant: miembros e invitaciones.
    public const string MembersRead = "identity.members.read";
    public const string MembersInvite = "identity.members.invite";
    public const string MembersManage = "identity.members.manage";

    // Plataforma (SuperAdmin): suplantar el rol Admin de un tenant, con motivo y tiempo limitado.
    public const string Impersonate = "platform.tenants.impersonate";
}

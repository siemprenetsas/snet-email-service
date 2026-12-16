namespace Core.Modules.Identity.Contracts;

public static class IdentityPermissions
{
    // Tenant: miembros e invitaciones.
    public const string MembersRead = "identity.members.read";
    public const string MembersInvite = "identity.members.invite";
    public const string MembersManage = "identity.members.manage";

    public const string ApiKeysManage = "identity.apikeys.manage";
    public const string ConnectionsManage = "identity.connections.manage";
    public const string IntegrationRead = "identity.integration.read";

    // Plataforma (SuperAdmin): suplantar el rol Admin de un tenant, con motivo y tiempo limitado.
    public const string Impersonate = "platform.tenants.impersonate";
}
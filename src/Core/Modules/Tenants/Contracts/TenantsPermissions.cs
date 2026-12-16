namespace Core.Modules.Tenants.Contracts;

// Permisos de plataforma (rol SuperAdmin) sobre tenants. La gestión completa (suspender, planes) llega en F9.
public static class TenantsPermissions
{
    public const string Read = "platform.tenants.read";
    public const string Create = "platform.tenants.create";
}

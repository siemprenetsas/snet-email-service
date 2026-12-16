namespace Core.Modules.Identity;

// Roles fijos de un tenant (membresía). El código autoriza por permiso, nunca por rol (ver `RolePermissions`).
internal enum TenantRole
{
    Admin,
    Editor,
    Viewer,
}

// Rol de plataforma del usuario. SuperAdmin gestiona tenants; no tiene permisos de tenant salvo en suplantación.
internal enum PlatformRole
{
    None,
    SuperAdmin,
}

namespace Core.Shared;

// Única fuente del usuario y el tenant actuales. En HTTP sale de los claims de la sesión; en el Worker,
// del TenantId del envelope de Wolverine; en tareas de plataforma, de ITenantContextSetter.
public interface ITenantContext
{
    Guid? TenantId { get; }

    Guid? UserId { get; }

    // Usuario de plataforma que suplanta a otro (claim `impersonator_id`).
    Guid? ImpersonatorId { get; }

    bool IsAuthenticated { get; }

    bool HasPermission(string permission);
}

// Establece el contexto fuera de una petición HTTP (mensajes, jobs de plataforma). Solo infraestructura y
// funciones de plataforma auditadas lo usan.
public interface ITenantContextSetter
{
    void Set(Guid? tenantId, Guid? userId = null, Guid? impersonatorId = null);
}

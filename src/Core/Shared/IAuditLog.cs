namespace Core.Shared;

// Registro explícito de auditoría (ver skill `auditing`). Agrega la entrada al DbContext actual: se guarda en la
// misma transacción que la operación (SaveChangesAndFlushMessagesAsync del handler).
// `data` contiene IDs y valores no sensibles: nunca contraseñas, tokens ni contenido personal completo.
public interface IAuditLog
{
    // Acción de negocio: "<module>.<entity>.<verbo>".
    void RecordBusiness(string action, string entityType, Guid entityId, object? data = null);

    // Evento de seguridad: "security.<área>.<verbo>". El usuario y el tenant salen del contexto actual,
    // salvo que se indiquen (por ejemplo, un login fallido aún no tiene usuario autenticado).
    void RecordSecurity(string action, object? data = null, Guid? userId = null, Guid? tenantId = null);
}

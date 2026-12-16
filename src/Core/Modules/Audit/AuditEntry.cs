namespace Core.Modules.Audit;

// Registro de auditoría, solo inserción (ver skill `auditing`). Vive en la tabla particionada por mes
// `audit_entries`; la PK incluye la columna de partición.
internal sealed class AuditEntry
{
    private AuditEntry()
    {
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();

    public DateTimeOffset OccurredAt { get; private init; }

    public AuditKind Kind { get; private init; }

    public string Action { get; private init; } = string.Empty;

    public Guid? TenantId { get; private init; }

    public Guid? UserId { get; private init; }

    public Guid? ImpersonatorId { get; private init; }

    public string? EntityType { get; private init; }

    public Guid? EntityId { get; private init; }

    // JSON con IDs y valores no sensibles (o el antes y después de un cambio de entidad).
    public string? Data { get; private init; }

    public string? Ip { get; private init; }

    public string? CorrelationId { get; private init; }

    internal static AuditEntry Create(
        AuditKind kind,
        string action,
        DateTimeOffset occurredAt,
        AuditActor actor,
        string? entityType = null,
        Guid? entityId = null,
        string? data = null) => new()
        {
            Kind = kind,
            Action = action,
            OccurredAt = occurredAt,
            TenantId = actor.TenantId,
            UserId = actor.UserId,
            ImpersonatorId = actor.ImpersonatorId,
            Ip = actor.Ip,
            CorrelationId = actor.CorrelationId,
            EntityType = entityType,
            EntityId = entityId,
            Data = data,
        };
}

internal enum AuditKind
{
    EntityChange,
    Business,
    Security,
}

// Quién y desde dónde: lo resuelve AuditActorProvider con el contexto actual.
internal sealed record AuditActor(Guid? TenantId, Guid? UserId, Guid? ImpersonatorId, string? Ip, string? CorrelationId);

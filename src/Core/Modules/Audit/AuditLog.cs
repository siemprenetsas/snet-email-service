using System.Text.Json;
using System.Text.Json.Serialization;
using Core.Infrastructure.Persistence;
using Core.Shared;

namespace Core.Modules.Audit;

// Implementación de IAuditLog: agrega la entrada al DbContext del scope. La guarda el SaveChanges del caso de
// uso, en la misma transacción que la operación.
internal sealed class AuditLog(AppDbContext db, AuditActorProvider actors, TimeProvider clock) : IAuditLog
{
    // camelCase y enums como texto: el JSON de auditoría se lee sin conocer el código.
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public void RecordBusiness(string action, string entityType, Guid entityId, object? data = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        db.Set<AuditEntry>().Add(AuditEntry.Create(
            AuditKind.Business, action, clock.GetUtcNow(), actors.Current(), entityType, entityId, Serialize(data)));
    }

    public void RecordSecurity(string action, object? data = null, Guid? userId = null, Guid? tenantId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        db.Set<AuditEntry>().Add(AuditEntry.Create(
            AuditKind.Security, action, clock.GetUtcNow(), actors.Current(userId, tenantId), data: Serialize(data)));
    }

    private static string? Serialize(object? data) => data is null ? null : JsonSerializer.Serialize(data, JsonOptions);
}

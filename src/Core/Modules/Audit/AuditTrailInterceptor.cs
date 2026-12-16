using System.Reflection;
using System.Text.Json;
using Core.Infrastructure.Persistence;
using Core.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Core.Modules.Audit;

// Cambios de entidades IAuditable: guarda el antes y el después de cada propiedad modificada, en el mismo
// SaveChanges. Omite las propiedades [AuditIgnore] y las columnas de sistema.
internal sealed class AuditTrailInterceptor(AuditActorProvider actors, TimeProvider clock)
    : SaveChangesInterceptor, IAppSaveChangesInterceptor
{
    private static readonly HashSet<string> SystemProperties =
        [nameof(IAuditable.CreatedAt), nameof(IAuditable.CreatedBy), nameof(IAuditable.UpdatedAt), nameof(IAuditable.UpdatedBy), "xmin"];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Record(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Record(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();
        var changed = context.ChangeTracker.Entries<IAuditable>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();
        if (changed.Count == 0)
        {
            return;
        }

        DateTimeOffset now = clock.GetUtcNow();
        AuditActor actor = actors.Current();
        foreach (EntityEntry<IAuditable> entry in changed)
        {
            string entityType = entry.Metadata.ClrType.Name;
            string verb = entry.State switch
            {
                EntityState.Added => "created",
                EntityState.Deleted => "deleted",
                _ => "updated",
            };
            Guid? entityId = entry.Property("Id").CurrentValue as Guid?;
            Guid? tenantId = entry.Entity is ITenantOwned owned ? owned.TenantId : actor.TenantId;

            context.Add(AuditEntry.Create(
                AuditKind.EntityChange,
                $"entity.{ToSnake(entityType)}.{verb}",
                now,
                actor with { TenantId = tenantId },
                entityType,
                entityId,
                JsonSerializer.Serialize(Changes(entry), AuditLog.JsonOptions)));
        }
    }

    private static Dictionary<string, object?> Changes(EntityEntry entry)
    {
        var changes = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (PropertyEntry property in entry.Properties)
        {
            string name = property.Metadata.Name;
            if (SystemProperties.Contains(name) || IsIgnored(property))
            {
                continue;
            }

            switch (entry.State)
            {
                case EntityState.Added:
                    changes[name] = new { after = property.CurrentValue };
                    break;
                case EntityState.Deleted:
                    changes[name] = new { before = property.OriginalValue };
                    break;
                case EntityState.Modified when property.IsModified && !Equals(property.OriginalValue, property.CurrentValue):
                    changes[name] = new { before = property.OriginalValue, after = property.CurrentValue };
                    break;
                default:
                    break;
            }
        }

        return changes;
    }

    private static bool IsIgnored(PropertyEntry property) =>
        property.Metadata.PropertyInfo?.GetCustomAttribute<AuditIgnoreAttribute>(inherit: true) is not null;

    private static string ToSnake(string name) =>
        string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? $"_{char.ToLowerInvariant(c)}" : $"{char.ToLowerInvariant(c)}"));
}

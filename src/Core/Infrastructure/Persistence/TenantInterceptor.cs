using Core.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Core.Infrastructure.Persistence;

// Protege el TenantId de las entidades ITenantOwned al guardar (ver skill `multitenancy`):
//  - al insertar sin TenantId, asigna el del contexto (sin tenant en contexto, falla);
//  - con un tenant en contexto, rechaza insertar, modificar o borrar filas de otro tenant.
// Sin tenant en contexto (funciones de plataforma), la entidad debe traer su TenantId explícito.
internal sealed class TenantInterceptor(ITenantContext tenantContext) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        Guid? current = tenantContext.TenantId;
        foreach (var entry in context.ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached)
            {
                continue;
            }

            var property = entry.Property(nameof(ITenantOwned.TenantId));
            Guid tenantId = (Guid)property.CurrentValue!;

            if (entry.State == EntityState.Added && tenantId == Guid.Empty)
            {
                property.CurrentValue = current ?? throw new InvalidOperationException(
                    $"No hay tenant en el contexto para insertar {entry.Metadata.ClrType.Name}.");
                continue;
            }

            if (current is not null && tenantId != current)
            {
                throw new InvalidOperationException(
                    $"Intento de modificar {entry.Metadata.ClrType.Name} de otro tenant.");
            }
        }
    }
}

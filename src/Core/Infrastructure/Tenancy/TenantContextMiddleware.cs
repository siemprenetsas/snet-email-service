using Core.Shared;
using Wolverine;

namespace Core.Infrastructure.Tenancy;

// Middleware global de Wolverine (Worker): restablece el tenant desde el envelope antes de cada handler.
// La Api lo escribe en el envelope al publicar (outbox con TenantId, ver MessagingExtensions).
public static class TenantContextMiddleware
{
    public static void Before(Envelope envelope, ITenantContextSetter tenantContext)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(tenantContext);

        tenantContext.Set(Guid.TryParse(envelope.TenantId, out Guid tenantId) ? tenantId : null);
    }
}

namespace Core.Shared;

// Entidad de datos de un tenant. AppDbContext le aplica el filtro global por tenant y TenantInterceptor
// asigna y protege su TenantId (ver skill `multitenancy`).
public interface ITenantOwned
{
    Guid TenantId { get; }
}

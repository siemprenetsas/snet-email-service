using Core.Shared;

namespace Core.Modules.Tenants.Contracts;

// Evento de integración: Identity lo escucha para invitar al primer Admin del tenant.
public sealed record TenantCreated(Guid TenantId, string TenantName, string AdminEmail) : IIntegrationEvent;

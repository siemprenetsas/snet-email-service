using System.Diagnostics;
using Core.Shared;
using Microsoft.AspNetCore.Http;

namespace Core.Modules.Audit;

// Datos comunes de todo registro: tenant, usuario y suplantador del contexto, IP del cliente y trace id.
internal sealed class AuditActorProvider(ITenantContext tenantContext, IHttpContextAccessor httpContextAccessor)
{
    public AuditActor Current(Guid? userId = null, Guid? tenantId = null) => new(
        tenantId ?? tenantContext.TenantId,
        userId ?? tenantContext.UserId,
        tenantContext.ImpersonatorId,
        httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
        Activity.Current?.TraceId.ToString());
}

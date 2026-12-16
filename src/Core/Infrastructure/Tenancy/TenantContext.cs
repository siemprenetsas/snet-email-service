using System.Security.Claims;
using Core.Shared;
using Core.Shared.Security;
using Microsoft.AspNetCore.Http;

namespace Core.Infrastructure.Tenancy;

// Contexto del usuario y el tenant actuales (scoped). Si alguien lo estableció explícitamente (middleware de
// Wolverine, funciones de plataforma), manda ese valor; si no, se lee de los claims de la petición HTTP.
// Sin petición ni valor explícito, no hay tenant: las consultas a ITenantOwned no devuelven filas.
internal sealed class TenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext, ITenantContextSetter
{
    private Explicit? _explicit;

    public Guid? TenantId => _explicit is { } e ? e.TenantId : ReadGuid(User, AppClaimTypes.TenantId);

    public Guid? UserId => _explicit is { } e ? e.UserId : ReadGuid(User, ClaimTypes.NameIdentifier);

    public Guid? ImpersonatorId => _explicit is { } e ? e.ImpersonatorId : ReadGuid(User, AppClaimTypes.ImpersonatorId);

    public bool IsAuthenticated => _explicit is { } e ? e.UserId is not null : User?.Identity?.IsAuthenticated == true;

    // Los mensajes y jobs no llevan permisos: la autorización ocurre al aceptar la petición que los originó.
    public bool HasPermission(string permission) =>
        _explicit is null && User?.HasClaim(AppClaimTypes.Permission, permission) == true;

    public void Set(Guid? tenantId, Guid? userId = null, Guid? impersonatorId = null) =>
        _explicit = new Explicit(tenantId, userId, impersonatorId);

    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    private static Guid? ReadGuid(ClaimsPrincipal? user, string claimType) =>
        user?.Identity?.IsAuthenticated == true && Guid.TryParse(user.FindFirstValue(claimType), out Guid value)
            ? value
            : null;

    private sealed record Explicit(Guid? TenantId, Guid? UserId, Guid? ImpersonatorId);
}

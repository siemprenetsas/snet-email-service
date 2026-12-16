using Microsoft.AspNetCore.Builder;

namespace Core.Shared.Http;

// Declaración de autorización de los endpoints (ver skill `authorization`). Todo endpoint usa una de estas
// o AllowAnonymous explícito; lo verifica el test de convención.
public static class AuthorizationEndpointExtensions
{
    // Exige el permiso: la policy con ese nombre la crea PermissionPolicyProvider (claim `permission`).
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        return builder.RequireAuthorization(permission);
    }

    // Solo exige sesión iniciada, sin permiso de negocio: endpoints de la propia sesión (me, logout, cambiar
    // tenant o contraseña).
    public static TBuilder RequireSession<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder => builder.RequireAuthorization();
}

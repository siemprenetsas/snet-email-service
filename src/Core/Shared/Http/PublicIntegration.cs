using Microsoft.AspNetCore.Http;

namespace Core.Shared.Http;

// Endpoint de la API pública: acepta API keys (`Authorization: Bearer sk_...`) además de la sesión de la SPA y
// figura en el documento público. Los límites por credencial, la idempotencia y la auditoría de uso se aplican a
// las peticiones de integración (con credencial Bearer); la SPA usa la misma ruta con su cookie.
public sealed record PublicIntegration(bool RequiresIdempotency = false)
{
    public static PublicIntegration? Of(HttpContext context) =>
        context?.GetEndpoint()?.Metadata.GetMetadata<PublicIntegration>();

    // Petición de una integración a un endpoint público.
    public static bool IsIntegrationRequest(HttpContext context) =>
        Of(context) is not null &&
        context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
}

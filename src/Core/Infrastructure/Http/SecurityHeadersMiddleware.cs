using Core.Infrastructure.Storage;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Core.Infrastructure.Http;

// Cabeceras de seguridad en todas las respuestas (hallazgo de `security-audit` de F0):
//  - CSP: solo recursos propios; sin iframes de terceros (frame-ancestors 'none'). Los estilos inline los usan
//    Radix y los gráficos de shadcn; los scripts no admiten inline.
//  - Imágenes: además de las propias, cualquier https (CDN de las plantillas e imágenes externas que muestra la
//    vista previa) y el origen del almacén público aunque sea http (proveedor Local). Los scripts siguen en 'self'.
//  - HSTS fuera de Development (en local la app corre por http).
// La referencia de Scalar (/scalar, solo Development) carga recursos de su CDN: no lleva CSP.
internal sealed class SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment environment, IOptions<StorageOptions> storage)
{
    private readonly string _contentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
        $"img-src 'self' data: https: {storage.Value.PublicOrigin}; " +
        "font-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; " +
        "frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        IHeaderDictionary headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
        headers.XFrameOptions = "DENY";

        if (!context.Request.Path.StartsWithSegments("/scalar", StringComparison.OrdinalIgnoreCase))
        {
            headers.ContentSecurityPolicy = _contentSecurityPolicy;
        }

        if (!environment.IsDevelopment())
        {
            headers.StrictTransportSecurity = "max-age=31536000; includeSubDomains";
        }

        return next(context);
    }
}

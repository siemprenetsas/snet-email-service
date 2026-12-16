using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace Core.Infrastructure.Http;

// Cabeceras de seguridad en todas las respuestas (hallazgo de `security-audit` de F0):
//  - CSP: solo recursos propios; sin iframes de terceros (frame-ancestors 'none'). Los estilos inline los usan
//    Radix y los gráficos de shadcn; los scripts no admiten inline.
//  - HSTS fuera de Development (en local la app corre por http).
// La referencia de Scalar (/scalar, solo Development) carga recursos de su CDN: no lleva CSP.
internal sealed class SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment environment)
{
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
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
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
        }

        if (!environment.IsDevelopment())
        {
            headers.StrictTransportSecurity = "max-age=31536000; includeSubDomains";
        }

        return next(context);
    }
}

using Core.Shared.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Core.Infrastructure.Http;

// CSRF de la SPA (sesión por cookie) con Fetch Metadata (OWASP): una petición que cambia estado y llega desde otro
// origen se rechaza.
//  - Navegadores actuales: envían Sec-Fetch-Site; solo se aceptan `same-origin` y `none` (acción directa del usuario).
//  - Navegadores sin Fetch Metadata: si hay Origin, debe coincidir con el host de la petición.
//  - Clientes que no son navegador (API keys en F2) no envían ninguno de los dos y pasan: CSRF solo afecta a
//    navegadores con cookies.
// Complementa la cookie SameSite=Lax. Equivale a la protección automática anunciada para .NET 11, que el SDK
// instalado aún no incluye.
internal sealed class CsrfProtectionMiddleware(RequestDelegate next, IProblemDetailsService problemDetails)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (IsStateChanging(context.Request.Method) && IsCrossOrigin(context.Request))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Solicitud rechazada.",
                Detail = "La solicitud proviene de otro sitio.",
            };
            problem.Extensions[ProblemDetailsExtensions.CodeKey] = "common.csrf_rejected";
            await problemDetails.WriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
            return;
        }

        await next(context);
    }

    private static bool IsStateChanging(string method) =>
        !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method) && !HttpMethods.IsTrace(method);

    private static bool IsCrossOrigin(HttpRequest request)
    {
        string? fetchSite = request.Headers["Sec-Fetch-Site"];
        if (!string.IsNullOrEmpty(fetchSite))
        {
            return fetchSite is not ("same-origin" or "none");
        }

        string? origin = request.Headers.Origin;
        if (string.IsNullOrEmpty(origin))
        {
            return false;
        }

        return !Uri.TryCreate(origin, UriKind.Absolute, out Uri? originUri)
            || !string.Equals(originUri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }
}

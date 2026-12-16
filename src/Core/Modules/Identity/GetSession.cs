using Core.Modules.Identity.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Wolverine.Attributes;

namespace Core.Modules.Identity;

// Estado de la sesión (anónimo incluido): la SPA lo consulta al arrancar.
public static class GetSession
{
    [WolverineIgnore]
    internal sealed class Handler(SessionReader reader, IHttpContextAccessor httpContextAccessor)
    {
        public Task<SessionResponse> Handle(CancellationToken cancellationToken) =>
            reader.ReadAsync(httpContextAccessor.HttpContext!.User, cancellationToken);
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/session",
                async Task<Ok<SessionResponse>> (Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.Handle(cancellationToken)))
            .WithName(nameof(GetSession))
            .WithSummary("Devuelve la sesión actual (o que no hay sesión)")
            .AllowAnonymous();
}

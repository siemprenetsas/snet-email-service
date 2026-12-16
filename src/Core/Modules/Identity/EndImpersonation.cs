using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Sessions;
using Core.Shared;
using Core.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Identity;

public static class EndImpersonation
{
    [WolverineIgnore]
    internal sealed class Handler(
        UserManager<User> userManager,
        IHttpContextAccessor httpContextAccessor,
        ITenantContext tenantContext,
        SessionSignIn session,
        SessionReader reader,
        IDbContextOutbox<AppDbContext> outbox,
        IAuditLog audit)
    {
        public async Task<Result<SessionResponse>> Handle(CancellationToken cancellationToken)
        {
            if (tenantContext.ImpersonatorId is null)
            {
                return IdentityErrors.NotImpersonating;
            }

            User? user = await userManager.GetUserAsync(httpContextAccessor.HttpContext!.User);
            if (user is null)
            {
                return IdentityErrors.InvalidCredentials;
            }

            audit.RecordSecurity("security.impersonation.ended", new { tenantContext.TenantId });
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            var principal = await session.SignInAsync(user, tenantId: null);
            return await reader.ReadAsync(principal, cancellationToken);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapDelete(
                "/impersonation",
                async (Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(EndImpersonation))
            .WithSummary("Termina la suplantación activa")
            .RequireSession();
}

using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Sessions;
using Core.Shared;
using Core.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Identity;

public static class Logout
{
    [WolverineIgnore]
    internal sealed class Handler(SessionSignIn session, IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
    {
        public async Task Handle(CancellationToken cancellationToken)
        {
            audit.RecordSecurity("security.logout");
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            await session.SignOutAsync();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapDelete(
                "/session",
                async Task<NoContent> (Handler handler, CancellationToken cancellationToken) =>
                {
                    await handler.Handle(cancellationToken);
                    return TypedResults.NoContent();
                })
            .WithName(nameof(Logout))
            .WithSummary("Cierra la sesión")
            .RequireSession();
}

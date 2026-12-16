using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Shared;
using Core.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Identity;

public static class RevokeInvitation
{
    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit, TimeProvider clock)
    {
        public async Task<Result> Handle(Guid invitationId, CancellationToken cancellationToken)
        {
            Invitation? invitation = await outbox.DbContext.Set<Invitation>()
                .FirstOrDefaultAsync(i => i.Id == invitationId, cancellationToken);
            if (invitation is null)
            {
                return IdentityErrors.InvitationNotFound;
            }

            Result revoked = invitation.Revoke(clock.GetUtcNow());
            if (revoked.IsFailure)
            {
                return revoked;
            }

            audit.RecordSecurity("security.invitation.revoked", new { invitationId });
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapDelete(
                "/invitations/{invitationId:guid}",
                async (Guid invitationId, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(invitationId, cancellationToken)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(RevokeInvitation))
            .WithSummary("Revoca una invitación pendiente")
            .RequirePermission(IdentityPermissions.MembersInvite);
}

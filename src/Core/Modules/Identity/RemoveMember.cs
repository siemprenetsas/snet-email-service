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

// Quita a un miembro del tenant (su usuario sigue existiendo). El tenant nunca queda sin Admin.
public static class RemoveMember
{
    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
    {
        public async Task<Result> Handle(Guid membershipId, CancellationToken cancellationToken)
        {
            AppDbContext db = outbox.DbContext;
            Membership? membership = await db.Set<Membership>().FirstOrDefaultAsync(m => m.Id == membershipId, cancellationToken);
            if (membership is null)
            {
                return IdentityErrors.MemberNotFound;
            }

            int admins = await db.Set<Membership>().CountAsync(m => m.Role == TenantRole.Admin, cancellationToken);
            Result allowed = membership.EnsureCanBeRemoved(admins);
            if (allowed.IsFailure)
            {
                return allowed;
            }

            db.Set<Membership>().Remove(membership);
            audit.RecordSecurity("security.membership.removed", new { membershipId, membership.UserId });
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapDelete(
                "/members/{membershipId:guid}",
                async (Guid membershipId, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(membershipId, cancellationToken)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(RemoveMember))
            .WithSummary("Quita a un miembro del tenant")
            .RequirePermission(IdentityPermissions.MembersManage);
}

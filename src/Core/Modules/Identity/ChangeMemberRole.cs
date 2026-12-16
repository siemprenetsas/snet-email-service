using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Shared;
using Core.Shared.Http;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Identity;

// Cambia el rol de un miembro. El tenant nunca queda sin Admin. El nuevo rol rige en la siguiente revalidación
// de la sesión del miembro (máximo 1 minuto).
public static class ChangeMemberRole
{
    public sealed record Request(string Role);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.Role).ValidRole();
    }

    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
    {
        public async Task<Result> Handle(Guid membershipId, Request request, CancellationToken cancellationToken)
        {
            AppDbContext db = outbox.DbContext;
            Membership? membership = await db.Set<Membership>().FirstOrDefaultAsync(m => m.Id == membershipId, cancellationToken);
            if (membership is null)
            {
                return IdentityErrors.MemberNotFound;
            }

            TenantRole previous = membership.Role;
            int admins = await db.Set<Membership>().CountAsync(m => m.Role == TenantRole.Admin, cancellationToken);
            Result changed = membership.ChangeRole(IdentityValidation.ParseRole(request.Role), admins);
            if (changed.IsFailure)
            {
                return changed;
            }

            audit.RecordSecurity(
                "security.membership.role_changed",
                new { membershipId, membership.UserId, from = previous.ToString(), to = membership.Role.ToString() });
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPut(
                "/members/{membershipId:guid}/role",
                async (Guid membershipId, Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(membershipId, request, cancellationToken)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(ChangeMemberRole))
            .WithSummary("Cambia el rol de un miembro del tenant")
            .WithValidation<Request>()
            .RequirePermission(IdentityPermissions.MembersManage);
}

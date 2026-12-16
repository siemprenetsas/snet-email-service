using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;

namespace Core.Modules.Identity;

// Invitaciones del tenant activo que aún no se aceptaron (pendientes, vencidas o revocadas).
public static class ListInvitations
{
    public sealed record Item(Guid Id, string Email, string Role, string Status, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt);

    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db, TimeProvider clock)
    {
        public async Task<List<Item>> Handle(CancellationToken cancellationToken)
        {
            DateTimeOffset now = clock.GetUtcNow();
            List<Invitation> invitations = await db.Set<Invitation>()
                .AsNoTracking()
                .Where(i => i.AcceptedAt == null)
                .OrderByDescending(i => i.Id)
                .Take(200)
                .ToListAsync(cancellationToken);

            return [.. invitations.Select(i =>
                new Item(i.Id, i.Email, i.Role.ToString(), i.StatusAt(now).ToString(), i.ExpiresAt, i.CreatedAt))];
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/invitations",
                async Task<Ok<List<Item>>> (Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.Handle(cancellationToken)))
            .WithName(nameof(ListInvitations))
            .WithSummary("Lista las invitaciones del tenant que no se han aceptado")
            .RequirePermission(IdentityPermissions.MembersRead);
}

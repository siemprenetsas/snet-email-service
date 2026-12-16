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

// Miembros del tenant activo (el filtro de tenant acota las membresías).
public static class ListMembers
{
    public sealed record Item(Guid MembershipId, Guid UserId, string Email, string DisplayName, string Role, DateTimeOffset JoinedAt);

    [WolverineIgnore]
    internal sealed class Handler(AppDbContext db)
    {
        public Task<List<Item>> Handle(CancellationToken cancellationToken) =>
            (from m in db.Set<Membership>().AsNoTracking()
             join u in db.Set<User>() on m.UserId equals u.Id
             orderby u.DisplayName
             select new Item(m.Id, u.Id, u.Email!, u.DisplayName, m.Role.ToString(), m.CreatedAt))
                .ToListAsync(cancellationToken);
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapGet(
                "/members",
                async Task<Ok<List<Item>>> (Handler handler, CancellationToken cancellationToken) =>
                    TypedResults.Ok(await handler.Handle(cancellationToken)))
            .WithName(nameof(ListMembers))
            .WithSummary("Lista los miembros del tenant")
            .RequirePermission(IdentityPermissions.MembersRead);
}

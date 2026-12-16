using Core.Infrastructure.Http;
using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Modules.Tenants.Contracts;
using Core.Shared;
using Core.Shared.Http;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Identity;

// Invita a una persona al tenant activo. El enlace lleva el token en el fragmento (#): no llega a los logs.
public static class InviteMember
{
    public sealed record Request(string Email, string Role);

    public sealed record Response(Guid Id);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Email).ValidEmail();
            RuleFor(x => x.Role).ValidRole();
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(
        IDbContextOutbox<AppDbContext> outbox,
        ITenantContext tenantContext,
        ITenantsApi tenants,
        IOptions<AppUrlOptions> urls,
        IAuditLog audit,
        TimeProvider clock)
    {
        public async Task<Result<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            AppDbContext db = outbox.DbContext;
            Guid tenantId = tenantContext.TenantId!.Value;
            string email = EmailAddresses.Normalize(request.Email);
            string normalizedEmail = email.ToUpperInvariant();
            DateTimeOffset now = clock.GetUtcNow();

            bool isMember = await db.Set<Membership>()
                .Join(db.Set<User>(), m => m.UserId, u => u.Id, (m, u) => u.NormalizedEmail)
                .AnyAsync(e => e == normalizedEmail, cancellationToken);
            if (isMember)
            {
                return IdentityErrors.AlreadyMember;
            }

            bool pending = await db.Set<Invitation>()
                .AnyAsync(i => i.Email == email && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now, cancellationToken);
            if (pending)
            {
                return IdentityErrors.AlreadyInvited;
            }

            TenantRole role = IdentityValidation.ParseRole(request.Role);
            (Invitation invitation, string token) = Invitation.Create(tenantId, email, role, now);
            db.Set<Invitation>().Add(invitation);

            TenantInfo? tenant = await tenants.GetAsync(tenantId, cancellationToken);
            await outbox.PublishAsync(IdentityEmails.Invitation(
                email, tenant?.Name ?? string.Empty, role, urls.Value.Link($"invitations/accept#token={token}")));
            audit.RecordSecurity("security.invitation.created", new { invitationId = invitation.Id, role = role.ToString() });
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            return new Response(invitation.Id);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/invitations",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken))
                    .ToHttpResult(response => TypedResults.Created($"/api/v1/identity/invitations/{response.Id}", response)))
            .WithName(nameof(InviteMember))
            .WithSummary("Invita a una persona al tenant")
            .WithValidation<Request>()
            .RequirePermission(IdentityPermissions.MembersInvite);
}

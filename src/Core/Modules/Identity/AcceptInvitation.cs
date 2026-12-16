using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Sessions;
using Core.Modules.Tenants.Contracts;
using Core.Shared;
using Core.Shared.Http;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Identity;

// Acepta una invitación. Si el correo no tiene cuenta, la crea con nombre y contraseña; si ya la tiene, exige la
// sesión de esa cuenta. Crea la membresía y deja la sesión en el tenant de la invitación.
public static class AcceptInvitation
{
    public sealed record Request(string Token, string? DisplayName, string? Password);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Token).NotEmpty().WithMessage("El enlace no es válido.");
            RuleFor(x => x.DisplayName)
                .MaximumLength(User.DisplayNameMaxLength)
                .WithMessage($"El nombre admite máximo {User.DisplayNameMaxLength} caracteres.");
            RuleFor(x => x.Password).ValidPassword().When(x => x.Password is not null);
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(
        PlatformQueries platform,
        ITenantsApi tenants,
        UserManager<User> userManager,
        ITenantContext tenantContext,
        ITenantContextSetter tenantContextSetter,
        SessionSignIn session,
        SessionReader reader,
        IDbContextOutbox<AppDbContext> outbox,
        IAuditLog audit,
        TimeProvider clock)
    {
        public async Task<Result<SessionResponse>> Handle(Request request, CancellationToken cancellationToken)
        {
            Invitation? invitation = await platform.InvitationByTokenAsync(request.Token, cancellationToken);
            if (invitation is null || (await tenants.GetAsync(invitation.TenantId, cancellationToken))?.IsActive != true)
            {
                return IdentityErrors.InvitationNotFound;
            }

            DateTimeOffset now = clock.GetUtcNow();
            Result<User> account = await ResolveAccountAsync(invitation, request, now, cancellationToken);
            if (account.IsFailure)
            {
                return account.Error;
            }

            User user = account.Value;
            Result accepted = invitation.Accept(now);
            if (accepted.IsFailure)
            {
                return accepted.Error;
            }

            // Función de plataforma: la membresía nace en el tenant de la invitación, no en el de la sesión actual.
            tenantContextSetter.Set(invitation.TenantId, user.Id);
            outbox.DbContext.Set<Membership>().Add(Membership.Create(invitation.TenantId, user.Id, invitation.Role));
            audit.RecordSecurity("security.invitation.accepted", new { invitationId = invitation.Id }, user.Id, invitation.TenantId);
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            var principal = await session.SignInAsync(user, invitation.TenantId);
            return await reader.ReadAsync(principal, cancellationToken);
        }

        private async Task<Result<User>> ResolveAccountAsync(
            Invitation invitation,
            Request request,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            User? existing = await userManager.FindByEmailAsync(invitation.Email);
            if (existing is not null)
            {
                if (tenantContext.UserId is null)
                {
                    return IdentityErrors.InvitationLoginRequired;
                }

                if (tenantContext.UserId != existing.Id)
                {
                    return IdentityErrors.InvitationOtherAccount;
                }

                return await platform.MembershipAsync(existing.Id, invitation.TenantId, cancellationToken) is null
                    ? existing
                    : IdentityErrors.AlreadyMember;
            }

            if (string.IsNullOrWhiteSpace(request.DisplayName) || string.IsNullOrEmpty(request.Password))
            {
                return IdentityErrors.AccountDataRequired;
            }

            var user = User.Create(invitation.Email, request.DisplayName, PlatformRole.None, now);
            IdentityResult created = await userManager.CreateAsync(user, request.Password);
            return created.Succeeded ? user : created.ToError();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/invitations/accept",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(AcceptInvitation))
            .WithSummary("Acepta una invitación (crea la cuenta si no existe)")
            .WithValidation<Request>()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .AllowAnonymous();
}

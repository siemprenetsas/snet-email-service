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

public static class Login
{
    public sealed record Request(string Email, string Password);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Email).NotEmpty().WithMessage("El correo es obligatorio.");
            RuleFor(x => x.Password).NotEmpty().WithMessage("La contraseña es obligatoria.");
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        IPasswordHasher<User> passwordHasher,
        PlatformQueries platform,
        ITenantsApi tenants,
        SessionSignIn session,
        SessionReader reader,
        IDbContextOutbox<AppDbContext> outbox,
        IAuditLog audit)
    {
        public async Task<Result<SessionResponse>> Handle(Request request, CancellationToken cancellationToken)
        {
            User? user = await userManager.FindByEmailAsync(EmailAddresses.Normalize(request.Email));
            if (user is null)
            {
                // Mismo costo que verificar una contraseña: no revela por tiempo si el correo existe.
                _ = passwordHasher.HashPassword(null!, request.Password);
                audit.RecordSecurity("security.login.failed", new { reason = "unknown_user" });
                await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
                return IdentityErrors.InvalidCredentials;
            }

            SignInResult check = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
            if (!check.Succeeded)
            {
                audit.RecordSecurity(
                    check.IsLockedOut ? "security.login.locked_out" : "security.login.failed",
                    new { reason = check.IsLockedOut ? "locked_out" : "invalid_password" },
                    userId: user.Id);
                await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
                return check.IsLockedOut ? IdentityErrors.LockedOut : IdentityErrors.InvalidCredentials;
            }

            Guid? tenantId = await DefaultTenantAsync(user, cancellationToken);
            var principal = await session.SignInAsync(user, tenantId);
            audit.RecordSecurity("security.login.succeeded", null, userId: user.Id, tenantId: tenantId);
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            return await reader.ReadAsync(principal, cancellationToken);
        }

        // Con una sola membresía activa, entra directo a ese tenant; con varias, la SPA pide elegir.
        private async Task<Guid?> DefaultTenantAsync(User user, CancellationToken cancellationToken)
        {
            List<Membership> memberships = await platform.MembershipsOfUserAsync(user.Id, cancellationToken);
            IReadOnlyDictionary<Guid, TenantInfo> infos =
                await tenants.GetManyAsync([.. memberships.Select(m => m.TenantId)], cancellationToken);
            Guid[] active = [.. memberships
                .Where(m => infos.TryGetValue(m.TenantId, out TenantInfo? t) && t.IsActive)
                .Select(m => m.TenantId)];
            return active.Length == 1 ? active[0] : null;
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/session",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(Login))
            .WithSummary("Inicia sesión con correo y contraseña")
            .WithValidation<Request>()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .AllowAnonymous();
}

using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Sessions;
using Core.Shared;
using Core.Shared.Http;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Identity;

// Setup inicial: crea el primer SuperAdmin con el código de un solo uso que el MigrationService escribió en su
// log. Después queda cerrado para siempre. Dos intentos simultáneos chocan en la concurrencia de SetupState (409).
public static class CompleteSetup
{
    public sealed record Request(string Code, string Email, string DisplayName, string Password);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Code).NotEmpty().WithMessage("El código de configuración es obligatorio.");
            RuleFor(x => x.Email).ValidEmail();
            RuleFor(x => x.DisplayName)
                .NotEmpty().WithMessage("El nombre es obligatorio.")
                .MaximumLength(User.DisplayNameMaxLength).WithMessage($"El nombre admite máximo {User.DisplayNameMaxLength} caracteres.");
            RuleFor(x => x.Password).ValidPassword();
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(
        UserManager<User> userManager,
        SessionSignIn session,
        SessionReader reader,
        IDbContextOutbox<AppDbContext> outbox,
        IAuditLog audit,
        TimeProvider clock)
    {
        public async Task<Result<SessionResponse>> Handle(Request request, CancellationToken cancellationToken)
        {
            AppDbContext db = outbox.DbContext;
            if (await db.Set<User>().AnyAsync(u => u.PlatformRole == PlatformRole.SuperAdmin, cancellationToken))
            {
                return IdentityErrors.SetupAlreadyCompleted;
            }

            SetupState? state = await db.Set<SetupState>().FindAsync([SetupState.SingletonId], cancellationToken);
            DateTimeOffset now = clock.GetUtcNow();
            Result completed = state?.Complete(request.Code, now) ?? IdentityErrors.SetupCodeInvalid;
            if (completed.IsFailure)
            {
                audit.RecordSecurity("security.setup.failed");
                await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
                return completed.Error;
            }

            var user = User.Create(EmailAddresses.Normalize(request.Email), request.DisplayName, PlatformRole.SuperAdmin, now);
            IdentityResult created = await userManager.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                return created.ToError();
            }

            audit.RecordSecurity("security.setup.completed", null, userId: user.Id);
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            var principal = await session.SignInAsync(user, tenantId: null);
            return await reader.ReadAsync(principal, cancellationToken);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/setup",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(CompleteSetup))
            .WithSummary("Crea el primer SuperAdmin de la plataforma con el código de configuración")
            .WithValidation<Request>()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .AllowAnonymous();
}

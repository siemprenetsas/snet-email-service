using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Sessions;
using Core.Shared;
using Core.Shared.Http;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Identity;

// Cambia la contraseña de la sesión actual. Identity renueva el security stamp: las demás sesiones del usuario se
// cierran en la siguiente revalidación; la actual se reemite.
public static class ChangePassword
{
    public sealed record Request(string CurrentPassword, string NewPassword);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.CurrentPassword).NotEmpty().WithMessage("La contraseña actual es obligatoria.");
            RuleFor(x => x.NewPassword).ValidPassword();
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(
        UserManager<User> userManager,
        IHttpContextAccessor httpContextAccessor,
        SessionSignIn session,
        IDbContextOutbox<AppDbContext> outbox,
        IAuditLog audit)
    {
        public async Task<Result> Handle(Request request, CancellationToken cancellationToken)
        {
            var principal = httpContextAccessor.HttpContext!.User;
            User? user = await userManager.GetUserAsync(principal);
            if (user is null)
            {
                return IdentityErrors.InvalidCredentials;
            }

            IdentityResult changed = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            if (!changed.Succeeded)
            {
                return changed.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
                    ? IdentityErrors.CurrentPasswordIncorrect
                    : changed.ToError();
            }

            audit.RecordSecurity("security.password.changed");
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            (Guid? tenantId, ImpersonationGrant? impersonation) = SessionClaims.ReadSelection(principal);
            await session.SignInAsync(user, tenantId, impersonation);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPut(
                "/password",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(ChangePassword))
            .WithSummary("Cambia la contraseña de la sesión actual")
            .WithValidation<Request>()
            .RequireSession();
}

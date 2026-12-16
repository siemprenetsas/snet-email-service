using Core.Infrastructure.Persistence;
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

// Restablece la contraseña con el token del correo. Cierra las demás sesiones (security stamp) y desbloquea la cuenta.
public static class ResetPassword
{
    public sealed record Request(Guid UserId, string Token, string NewPassword);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.UserId).NotEmpty().WithMessage("El enlace no es válido.");
            RuleFor(x => x.Token).NotEmpty().WithMessage("El enlace no es válido.");
            RuleFor(x => x.NewPassword).ValidPassword();
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(
        UserManager<User> userManager,
        IDbContextOutbox<AppDbContext> outbox,
        IAuditLog audit)
    {
        public async Task<Result> Handle(Request request, CancellationToken cancellationToken)
        {
            User? user = await userManager.FindByIdAsync(request.UserId.ToString());
            if (user is null)
            {
                return IdentityErrors.ResetTokenInvalid;
            }

            // Desbloquea la cuenta en la misma actualización: con AutoSaveChanges desactivado, una segunda llamada de
            // UserManager que actualice al usuario rompería el control de concurrencia (ConcurrencyStamp).
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
            IdentityResult reset = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
            if (!reset.Succeeded)
            {
                return reset.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))
                    ? IdentityErrors.ResetTokenInvalid
                    : reset.ToError();
            }

            audit.RecordSecurity("security.password.reset", null, userId: user.Id);
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/password/reset",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken)).ToHttpResult(TypedResults.NoContent))
            .WithName(nameof(ResetPassword))
            .WithSummary("Restablece la contraseña con el enlace del correo")
            .WithValidation<Request>()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .AllowAnonymous();
}

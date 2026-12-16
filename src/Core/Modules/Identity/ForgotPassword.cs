using Core.Infrastructure.Http;
using Core.Infrastructure.Persistence;
using Core.Shared;
using Core.Shared.Http;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Identity;

// Envía el enlace para restablecer la contraseña. Responde 202 siempre: no revela si el correo tiene cuenta.
// El token va en el fragmento (#) del enlace: el navegador no lo envía al servidor ni queda en logs o trazas.
public static class ForgotPassword
{
    public sealed record Request(string Email);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.Email).ValidEmail();
    }

    [WolverineIgnore]
    internal sealed class Handler(
        UserManager<User> userManager,
        IOptions<AppUrlOptions> urls,
        IDbContextOutbox<AppDbContext> outbox,
        IAuditLog audit)
    {
        public async Task Handle(Request request, CancellationToken cancellationToken)
        {
            User? user = await userManager.FindByEmailAsync(EmailAddresses.Normalize(request.Email));
            if (user is null)
            {
                return;
            }

            string token = await userManager.GeneratePasswordResetTokenAsync(user);
            string link = urls.Value.Link($"reset-password#user={user.Id}&token={Uri.EscapeDataString(token)}");
            await outbox.PublishAsync(IdentityEmails.PasswordReset(user.Email!, user.DisplayName, link));
            audit.RecordSecurity("security.password.reset_requested", null, userId: user.Id);
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/password/forgot",
                async Task<Accepted> (Request request, Handler handler, CancellationToken cancellationToken) =>
                {
                    await handler.Handle(request, cancellationToken);
                    return TypedResults.Accepted((string?)null);
                })
            .WithName(nameof(ForgotPassword))
            .WithSummary("Envía un enlace para restablecer la contraseña")
            .WithValidation<Request>()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .AllowAnonymous();
}

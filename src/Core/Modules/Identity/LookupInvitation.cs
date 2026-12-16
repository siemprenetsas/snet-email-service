using Core.Modules.Tenants.Contracts;
using Core.Shared;
using Core.Shared.Http;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Wolverine.Attributes;

namespace Core.Modules.Identity;

// Datos de una invitación a partir de su token (pantalla de aceptar, sin sesión). POST para que el token no
// quede en la URL de la petición.
public static class LookupInvitation
{
    public sealed record Request(string Token);

    public sealed record Response(string TenantName, string Email, string Role, string Status, bool AccountExists);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.Token).NotEmpty().WithMessage("El enlace no es válido.");
    }

    [WolverineIgnore]
    internal sealed class Handler(PlatformQueries platform, ITenantsApi tenants, UserManager<User> userManager, TimeProvider clock)
    {
        public async Task<Result<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            Invitation? invitation = await platform.InvitationByTokenAsync(request.Token, cancellationToken);
            TenantInfo? tenant = invitation is null ? null : await tenants.GetAsync(invitation.TenantId, cancellationToken);
            if (invitation is null || tenant is not { IsActive: true })
            {
                return IdentityErrors.InvitationNotFound;
            }

            bool accountExists = await userManager.FindByEmailAsync(invitation.Email) is not null;
            return new Response(
                tenant.Name, invitation.Email, invitation.Role.ToString(), invitation.StatusAt(clock.GetUtcNow()).ToString(), accountExists);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/invitations/lookup",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(LookupInvitation))
            .WithSummary("Consulta una invitación por su token")
            .WithValidation<Request>()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .AllowAnonymous();
}

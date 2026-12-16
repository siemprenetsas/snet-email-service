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

public static class SwitchTenant
{
    public sealed record Request(Guid TenantId);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.TenantId).NotEmpty().WithMessage("El tenant es obligatorio.");
    }

    [WolverineIgnore]
    internal sealed class Handler(
        UserManager<User> userManager,
        IHttpContextAccessor httpContextAccessor,
        ITenantContext tenantContext,
        PlatformQueries platform,
        ITenantsApi tenants,
        SessionSignIn session,
        SessionReader reader,
        IDbContextOutbox<AppDbContext> outbox,
        IAuditLog audit)
    {
        public async Task<Result<SessionResponse>> Handle(Request request, CancellationToken cancellationToken)
        {
            if (tenantContext.ImpersonatorId is not null)
            {
                return IdentityErrors.AlreadyImpersonating;
            }

            User? user = await userManager.GetUserAsync(httpContextAccessor.HttpContext!.User);
            if (user is null
                || await platform.MembershipAsync(user.Id, request.TenantId, cancellationToken) is null
                || (await tenants.GetAsync(request.TenantId, cancellationToken))?.IsActive != true)
            {
                return IdentityErrors.NotAMember;
            }

            var principal = await session.SignInAsync(user, request.TenantId);
            audit.RecordSecurity("security.tenant.switched", null, tenantId: request.TenantId);
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            return await reader.ReadAsync(principal, cancellationToken);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPut(
                "/session/tenant",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(SwitchTenant))
            .WithSummary("Cambia el tenant activo de la sesión")
            .WithValidation<Request>()
            .RequireSession();
}

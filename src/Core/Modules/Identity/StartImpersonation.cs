using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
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

// SuperAdmin: opera un tenant con permisos de Admin por un tiempo limitado y con motivo obligatorio. Todo lo que
// haga queda auditado con su ImpersonatorId. La UI para iniciarla llega en F9.
public static class StartImpersonation
{
    public const int MinMinutes = 5;
    public const int MaxMinutes = 60;

    public sealed record Request(Guid TenantId, string Reason, int DurationMinutes);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.TenantId).NotEmpty().WithMessage("El tenant es obligatorio.");
            RuleFor(x => x.Reason)
                .NotEmpty().WithMessage("El motivo es obligatorio.")
                .Length(10, 500).WithMessage("El motivo debe tener entre 10 y 500 caracteres.");
            RuleFor(x => x.DurationMinutes)
                .InclusiveBetween(MinMinutes, MaxMinutes)
                .WithMessage($"La duración debe estar entre {MinMinutes} y {MaxMinutes} minutos.");
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(
        UserManager<User> userManager,
        IHttpContextAccessor httpContextAccessor,
        ITenantContext tenantContext,
        ITenantsApi tenants,
        SessionSignIn session,
        SessionReader reader,
        IDbContextOutbox<AppDbContext> outbox,
        IAuditLog audit,
        TimeProvider clock)
    {
        public async Task<Result<SessionResponse>> Handle(Request request, CancellationToken cancellationToken)
        {
            if (tenantContext.ImpersonatorId is not null)
            {
                return IdentityErrors.AlreadyImpersonating;
            }

            if ((await tenants.GetAsync(request.TenantId, cancellationToken))?.IsActive != true)
            {
                return IdentityErrors.TenantNotFound;
            }

            User? user = await userManager.GetUserAsync(httpContextAccessor.HttpContext!.User);
            if (user is not { IsSuperAdmin: true })
            {
                return IdentityErrors.InvalidCredentials;
            }

            var grant = new ImpersonationGrant(request.TenantId, clock.GetUtcNow().AddMinutes(request.DurationMinutes));
            var principal = await session.SignInAsync(user, tenantId: null, grant);
            audit.RecordSecurity(
                "security.impersonation.started",
                new { request.TenantId, request.Reason, grant.ExpiresAt },
                tenantId: request.TenantId);
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            return await reader.ReadAsync(principal, cancellationToken);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/impersonation",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken)).ToHttpResult(TypedResults.Ok))
            .WithName(nameof(StartImpersonation))
            .WithSummary("Inicia la suplantación de un tenant (SuperAdmin)")
            .WithValidation<Request>()
            .RequirePermission(IdentityPermissions.Impersonate);
}

using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Contracts;
using Core.Shared;
using Core.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;
using Core.Infrastructure.Auth;
using FluentValidation;
using Core.Shared.Security;

namespace Core.Modules.Identity;

public static class AuthorizationConsent
{
    // Permissions: lo que el agente podrá hacer en nombre de quien autoriza (sus permisos ∩ los scopes pedidos).
    public sealed record Response(string ClientId, string ClientName, string[] Scopes, string[] Permissions);
    public sealed record Request(string Ticket, bool Approved, Guid ExpectedUser, Guid ExpectedTenant);
    public sealed record Continuation(string Url);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(r => r.Ticket).Length(32).NotEmpty();
            RuleFor(r => r.ExpectedUser).NotEmpty();
            RuleFor(r => r.ExpectedTenant).NotEmpty();
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(ConsentStore store, IHttpContextAccessor http, ITenantContext tenant,
        IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
    {
        private static readonly Error Invalid = Error.Validation("identity.oauth.invalid", "La solicitud es inválida o ha vencido.");

        private async Task<PendingConsent?> ReadAsync(string ticket, bool consume)
        {
            var pending = await store.ReadAsync<PendingConsent>(ticket, consume);
            return tenant.ImpersonatorId is null && pending?.Browser == http.HttpContext!.Request.Cookies["__Host-consent"] ? pending : null;
        }

        public async Task<Result<Response>> GetAsync(string ticket)
        {
            var pending = await ReadAsync(ticket, false);
            if (pending is null)
            {
                return Invalid;
            }

            var permissions = http.HttpContext!.User.FindAll(AppClaimTypes.Permission).Select(c => c.Value);
            return new Response(pending.ClientId, pending.Name, pending.Scopes, IntegrationPermissions.Grant(pending.Scopes, permissions));
        }

        public async Task<Result<Continuation>> DecideAsync(Request request, CancellationToken ct)
        {
            if (tenant.UserId != request.ExpectedUser || tenant.TenantId != request.ExpectedTenant ||
                await ReadAsync(request.Ticket, true) is not { } consent)
            {
                return Invalid;
            }

            audit.RecordSecurity(request.Approved ? "security.oauth.approved" : "security.oauth.denied", new { consent.ClientId });
            await outbox.SaveChangesAndFlushMessagesAsync(ct);
            var decision = new ConsentDecision(consent, tenant.UserId.Value, tenant.TenantId.Value, request.Approved);
            return new Continuation("/connect/authorize?continuation=" + await store.SaveAsync(decision));
        }
    }

    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/consent/{ticket}", async (string ticket, Handler handler) =>
                (await handler.GetAsync(ticket)).ToHttpResult(TypedResults.Ok))
            .WithName("GetAuthorizationConsent").WithSummary("Consulta la autorización solicitada")
            .RequirePermission(IdentityPermissions.ConnectionsManage);
        group.MapPost("/consent", async (Request request, Handler handler, CancellationToken ct) =>
                (await handler.DecideAsync(request, ct)).ToHttpResult(TypedResults.Ok))
            .WithName("DecideAuthorizationConsent").WithSummary("Aprueba o rechaza la conexión")
            .WithValidation<Request>().RequirePermission(IdentityPermissions.ConnectionsManage);
    }
}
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

using FluentValidation;

namespace Core.Modules.Identity;

public static class CreateApiKey
{
    public sealed record Request(string Name, string[] Permissions, DateTimeOffset? ExpiresAt);
    public sealed record Response(Guid Id, string Secret);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator(TimeProvider clock)
        {
            RuleFor(r => r.Name).NotEmpty().MaximumLength(100);
            RuleFor(r => r.Permissions).NotEmpty();
            RuleForEach(r => r.Permissions).Equal(IdentityPermissions.IntegrationRead)
                .WithMessage("El permiso no está disponible para integraciones.");
            RuleFor(r => r.ExpiresAt).Must(at => at is null || at > clock.GetUtcNow())
                .WithMessage("La fecha de vencimiento debe ser futura.");
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, ITenantContext tenant, IAuditLog audit)
    {
        public async Task<Result<Response>> Handle(Request request, CancellationToken ct)
        {
            if (tenant.ImpersonatorId.HasValue || !request.Permissions.All(tenant.HasPermission))
            {
                return Error.Forbidden("identity.apikey.denied", "No puedes conceder esos permisos.");
            }

            var (key, secret) = ApiKey.Issue(request.Name, request.Permissions, request.ExpiresAt);
            outbox.DbContext.Add(key);
            audit.RecordSecurity("security.apikey.created", new { key.Id, key.Prefix, key.Permissions });
            await outbox.SaveChangesAndFlushMessagesAsync(ct);
            return new Response(key.Id, secret);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost("/api-keys", async (Request request, Handler handler, HttpResponse response, CancellationToken ct) =>
            {
                response.Headers.CacheControl = "no-store";
                return (await handler.Handle(request, ct)).ToHttpResult(r => TypedResults.Created($"/api/v1/identity/api-keys/{r.Id}", r));
            })
            .WithValidation<Request>().WithName(nameof(CreateApiKey)).WithSummary("Crea una clave de integración")
            .RequirePermission(IdentityPermissions.ApiKeysManage);
}
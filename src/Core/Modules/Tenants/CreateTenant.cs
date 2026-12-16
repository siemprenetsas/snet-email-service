using Core.Infrastructure.Persistence;
using Core.Modules.Tenants.Contracts;
using Core.Shared;
using Core.Shared.Http;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Wolverine.Attributes;
using Wolverine.EntityFrameworkCore;

namespace Core.Modules.Tenants;

// SuperAdmin: crea un tenant con su plan e invita a su primer Admin (Identity escucha TenantCreated).
public static class CreateTenant
{
    public const int EmailMaxLength = 256;

    public sealed record Request(string Name, Guid PlanId, string AdminEmail);

    public sealed record Response(Guid Id, string Name);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Name)
                .NotEmpty().WithMessage("El nombre es obligatorio.")
                .MaximumLength(Tenant.NameMaxLength)
                .WithMessage($"El nombre admite máximo {Tenant.NameMaxLength} caracteres.");
            RuleFor(x => x.PlanId).NotEmpty().WithMessage("El plan es obligatorio.");
            RuleFor(x => x.AdminEmail)
                .NotEmpty().WithMessage("El correo del administrador es obligatorio.")
                .MaximumLength(EmailMaxLength).WithMessage($"El correo admite máximo {EmailMaxLength} caracteres.")
                .EmailAddress().WithMessage("El correo no es válido.");
        }
    }

    [WolverineIgnore]
    internal sealed class Handler(IDbContextOutbox<AppDbContext> outbox, IAuditLog audit)
    {
        public async Task<Result<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            AppDbContext db = outbox.DbContext;
            if (!await db.Set<Plan>().AnyAsync(p => p.Id == request.PlanId, cancellationToken))
            {
                return TenantErrors.PlanNotFound;
            }

            Result<Tenant> created = Tenant.Create(request.Name, request.PlanId);
            if (created.IsFailure)
            {
                return created.Error;
            }

            Tenant tenant = created.Value;
            if (await db.Set<Tenant>().AnyAsync(t => t.Name == tenant.Name, cancellationToken))
            {
                return TenantErrors.NameTaken;
            }

            db.Set<Tenant>().Add(tenant);
            audit.RecordBusiness("tenants.tenant.created", nameof(Tenant), tenant.Id, new { request.PlanId });
            await outbox.PublishAsync(new TenantCreated(tenant.Id, tenant.Name, request.AdminEmail.Trim()));
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

            return new Response(tenant.Id, tenant.Name);
        }
    }

    internal static void Map(RouteGroupBuilder group) =>
        group.MapPost(
                "/",
                async (Request request, Handler handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(request, cancellationToken))
                    .ToHttpResult(response => TypedResults.Created($"/api/v1/tenants/{response.Id}", response)))
            .WithName(nameof(CreateTenant))
            .WithSummary("Crea un tenant e invita a su primer administrador")
            .WithValidation<Request>()
            .RequirePermission(TenantsPermissions.Create);
}

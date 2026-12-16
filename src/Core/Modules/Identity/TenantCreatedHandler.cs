using Core.Infrastructure.Email;
using Core.Infrastructure.Http;
using Core.Infrastructure.Persistence;
using Core.Modules.Tenants.Contracts;
using Core.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Core.Modules.Identity;

// Worker: al crear un tenant, invita a su primer Admin. Idempotente: si ya hay una invitación pendiente para ese
// correo en el tenant (reentrega del mensaje), no crea otra.
public static class TenantCreatedHandler
{
    public static async Task<SendSystemEmail?> Handle(
        TenantCreated message,
        AppDbContext db,
        ITenantContextSetter tenantContext,
        IAuditLog audit,
        IOptions<AppUrlOptions> urls,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(tenantContext);
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(urls);
        ArgumentNullException.ThrowIfNull(clock);

        // Función de plataforma: actúa dentro del tenant recién creado.
        tenantContext.Set(message.TenantId);

        string email = EmailAddresses.Normalize(message.AdminEmail);
        DateTimeOffset now = clock.GetUtcNow();
        if (await db.Set<Invitation>().AnyAsync(i => i.Email == email && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now, cancellationToken))
        {
            return null;
        }

        (Invitation invitation, string token) = Invitation.Create(message.TenantId, email, TenantRole.Admin, now);
        db.Set<Invitation>().Add(invitation);
        audit.RecordSecurity(
            "security.invitation.created",
            new { invitationId = invitation.Id, role = nameof(TenantRole.Admin) },
            tenantId: message.TenantId);

        return IdentityEmails.Invitation(
            email, message.TenantName, TenantRole.Admin, urls.Value.Link($"invitations/accept#token={token}"));
    }
}

using Core.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace Core.Modules.Identity;

// Lecturas que cruzan tenants (funciones de plataforma). Es el ÚNICO lugar del módulo que omite el filtro de
// tenant, y siempre acotado al usuario o al token de la petición. Lista permitida verificada por un test de
// arquitectura (ver skill `multitenancy`).
internal sealed class PlatformQueries(AppDbContext db)
{
    // Membresías del propio usuario en todos sus tenants (selector de tenant, login).
    public Task<List<Membership>> MembershipsOfUserAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Set<Membership>()
            .IgnoreQueryFilters([AppDbContext.TenantFilter])
            .AsNoTracking()
            .Where(m => m.UserId == userId)
            .ToListAsync(cancellationToken);

    public Task<Membership?> MembershipAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken) =>
        db.Set<Membership>()
            .IgnoreQueryFilters([AppDbContext.TenantFilter])
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.UserId == userId && m.TenantId == tenantId, cancellationToken);

    // El prefijo identifica una clave antes de que exista un tenant autenticado.
    public Task<ApiKey?> KeyByPrefixAsync(string prefix, CancellationToken cancellationToken) =>
        db.Set<ApiKey>().IgnoreQueryFilters([AppDbContext.TenantFilter]).AsNoTracking()
            .SingleOrDefaultAsync(k => k.Prefix == prefix, cancellationToken);

    // Invitación por el hash de su token (aceptar invitación, sin sesión o desde otro tenant).
    public Task<Invitation?> InvitationByTokenAsync(string token, CancellationToken cancellationToken)
    {
        string hash = SecureTokens.Hash(token);
        return db.Set<Invitation>()
            .IgnoreQueryFilters([AppDbContext.TenantFilter])
            .FirstOrDefaultAsync(i => i.TokenHash == hash, cancellationToken);
    }
}
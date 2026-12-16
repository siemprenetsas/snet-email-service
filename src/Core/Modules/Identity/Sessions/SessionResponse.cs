namespace Core.Modules.Identity.Sessions;

// Estado de la sesión que consume la SPA (contexto `auth` del router). Sin sesión: IsAuthenticated = false.
public sealed record SessionResponse(
    bool IsAuthenticated,
    bool SetupRequired,
    SessionUser? User,
    SessionTenant? Tenant,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<SessionMembership> Memberships,
    SessionImpersonation? Impersonation);

public sealed record SessionUser(Guid Id, string Email, string DisplayName, bool IsPlatformAdmin);

public sealed record SessionTenant(Guid Id, string Name, string Role);

public sealed record SessionMembership(Guid TenantId, string TenantName, string Role);

public sealed record SessionImpersonation(Guid TenantId, string TenantName, DateTimeOffset ExpiresAt);

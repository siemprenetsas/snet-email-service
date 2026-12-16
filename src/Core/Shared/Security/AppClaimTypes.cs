namespace Core.Shared.Security;

// Claims propios de la sesión (cookie) que leen ITenantContext y las policies de permisos.
public static class AppClaimTypes
{
    public const string TenantId = "tenant_id";

    // Un claim por permiso efectivo ("<module>.<acción>").
    public const string CredentialId = "credential_id";
    public const string OAuthClient = "oauth_client";

    public const string Permission = "permission";

    public const string ImpersonatorId = "impersonator_id";

    // Fin de la suplantación (Unix seconds). Pasada esa hora la sesión deja de ser válida.
    public const string ImpersonationExpiresAt = "impersonation_expires_at";
}
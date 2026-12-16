namespace Core.Shared.Http;

// Nombres de las policies de rate limiting (las define Infrastructure/Auth).
public static class RateLimitPolicies
{
    // Login, setup, recuperación y restablecimiento de contraseña, aceptar invitación: por IP.
    public const string Auth = "auth";

    // Vista previa de plantillas (renderiza en el servidor): por tenant y usuario o credencial.
    public const string TemplatePreview = "template-preview";
}

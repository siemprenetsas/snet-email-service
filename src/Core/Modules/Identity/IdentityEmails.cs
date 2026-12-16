using System.Net;
using Core.Infrastructure.Email;

namespace Core.Modules.Identity;

// Correos del sistema de Identity. Los datos variables se codifican para HTML. Las plantillas Liquid editables
// llegan en F3; estas son fijas.
internal static class IdentityEmails
{
    public static SendSystemEmail Invitation(string email, string tenantName, TenantRole role, string link)
    {
        string tenant = WebUtility.HtmlEncode(tenantName);
        string url = WebUtility.HtmlEncode(link);
        return new SendSystemEmail(
            email,
            $"Te invitaron a {tenantName}",
            $"""
             <p>Hola,</p>
             <p>Te invitaron a unirte a <strong>{tenant}</strong> con el rol <strong>{RoleName(role)}</strong>.</p>
             <p><a href="{url}">Aceptar la invitación</a></p>
             <p>El enlace vence en {(int)Identity.Invitation.Lifetime.TotalDays} días. Si no esperabas este correo, ignóralo.</p>
             """,
            $"""
             Te invitaron a unirte a {tenantName} con el rol {RoleName(role)}.
             Acepta la invitación en: {link}
             El enlace vence en {(int)Identity.Invitation.Lifetime.TotalDays} días. Si no esperabas este correo, ignóralo.
             """);
    }

    public static SendSystemEmail PasswordReset(string email, string displayName, string link)
    {
        string name = WebUtility.HtmlEncode(displayName);
        string url = WebUtility.HtmlEncode(link);
        return new SendSystemEmail(
            email,
            "Restablece tu contraseña",
            $"""
             <p>Hola {name},</p>
             <p>Recibimos una solicitud para restablecer tu contraseña.</p>
             <p><a href="{url}">Elegir una contraseña nueva</a></p>
             <p>El enlace vence en 2 horas. Si no lo pediste, ignora este correo: tu contraseña no cambia.</p>
             """,
            $"""
             Hola {displayName},
             Elige una contraseña nueva en: {link}
             El enlace vence en 2 horas. Si no lo pediste, ignora este correo.
             """,
            displayName);
    }

    private static string RoleName(TenantRole role) => role switch
    {
        TenantRole.Admin => "Administrador",
        TenantRole.Editor => "Editor",
        _ => "Lector",
    };
}

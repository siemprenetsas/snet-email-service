using Core.Shared;

namespace Core.Modules.Identity;

internal static class IdentityErrors
{
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("identity.login.invalid_credentials", "El correo o la contraseña no son correctos.");

    public static readonly Error LockedOut =
        Error.Unauthorized("identity.login.locked_out", "La cuenta está bloqueada temporalmente por intentos fallidos. Intenta más tarde.");

    public static readonly Error LastAdmin =
        Error.Conflict("identity.membership.last_admin", "El tenant debe conservar al menos un administrador.");

    public static readonly Error MemberNotFound =
        Error.NotFound("identity.membership.not_found", "El miembro no existe.");

    public static readonly Error NotAMember =
        Error.Forbidden("identity.membership.not_a_member", "No perteneces a ese tenant o no está activo.");

    public static readonly Error AlreadyMember =
        Error.Conflict("identity.membership.already_member", "La persona ya es miembro del tenant.");

    public static readonly Error AlreadyInvited =
        Error.Conflict("identity.invitation.already_invited", "Ya hay una invitación pendiente para ese correo.");

    public static readonly Error InvitationNotFound =
        Error.NotFound("identity.invitation.not_found", "La invitación no existe o el enlace no es válido.");

    public static readonly Error InvitationNotPending =
        Error.Conflict("identity.invitation.not_pending", "La invitación ya fue usada, revocada o venció.");

    public static readonly Error InvitationLoginRequired =
        Error.Unauthorized("identity.invitation.login_required", "Inicia sesión con la cuenta invitada para aceptar la invitación.");

    public static readonly Error InvitationOtherAccount =
        Error.Forbidden("identity.invitation.other_account", "La invitación es para otra cuenta de correo.");

    public static readonly Error AccountDataRequired =
        Error.Validation("identity.invitation.account_data_required", "Indica tu nombre y una contraseña para crear la cuenta.");

    public static readonly Error SetupAlreadyCompleted =
        Error.Conflict("identity.setup.already_completed", "La plataforma ya fue configurada.");

    public static readonly Error SetupCodeInvalid =
        Error.Validation("identity.setup.code_invalid", "El código de configuración no es válido o venció.");

    public static readonly Error ResetTokenInvalid =
        Error.Validation("identity.password.reset_token_invalid", "El enlace para restablecer la contraseña no es válido o venció.");

    public static readonly Error CurrentPasswordIncorrect =
        Error.Validation("identity.password.current_incorrect", "La contraseña actual no es correcta.");

    public static readonly Error TenantNotFound =
        Error.NotFound("identity.tenant.not_found", "El tenant no existe o no está activo.");

    public static readonly Error AlreadyImpersonating =
        Error.Conflict("identity.impersonation.active", "Ya hay una suplantación activa. Termínala antes de continuar.");

    public static readonly Error NotImpersonating =
        Error.Conflict("identity.impersonation.not_active", "No hay una suplantación activa.");

    public static Error PasswordRejected(string description) =>
        Error.Validation("identity.password.rejected", description);
}

using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Core.Shared;

namespace Core.Modules.Identity;

// Reglas compartidas por los validadores del módulo.
internal static class IdentityValidation
{
    public const int PasswordMinLength = 12;
    public const int PasswordMaxLength = 128;

    public static IRuleBuilderOptions<T, string?> ValidPassword<T>(this IRuleBuilder<T, string?> rule) =>
        rule.NotEmpty().WithMessage("La contraseña es obligatoria.")
            .MinimumLength(PasswordMinLength).WithMessage($"La contraseña debe tener al menos {PasswordMinLength} caracteres.")
            .MaximumLength(PasswordMaxLength).WithMessage($"La contraseña admite máximo {PasswordMaxLength} caracteres.");

    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("El correo es obligatorio.")
            .MaximumLength(User.EmailMaxLength).WithMessage($"El correo admite máximo {User.EmailMaxLength} caracteres.")
            .EmailAddress().WithMessage("El correo no es válido.");

    public static IRuleBuilderOptions<T, string> ValidRole<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(role => Enum.TryParse<TenantRole>(role, ignoreCase: false, out _))
            .WithMessage("El rol debe ser Admin, Editor o Viewer.");

    public static TenantRole ParseRole(string role) => Enum.Parse<TenantRole>(role);

    // Errores de Identity al crear o cambiar contraseñas → error de validación con el primer mensaje.
    public static Error ToError(this IdentityResult result) =>
        IdentityErrors.PasswordRejected(result.Errors.FirstOrDefault()?.Description ?? "No se pudo completar la operación.");
}

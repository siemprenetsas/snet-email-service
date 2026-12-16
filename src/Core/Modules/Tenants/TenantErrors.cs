using Core.Shared;

namespace Core.Modules.Tenants;

internal static class TenantErrors
{
    public static readonly Error NameRequired =
        Error.Validation("tenants.tenant.name_required", "El nombre es obligatorio.");

    public static readonly Error NameTooLong =
        Error.Validation("tenants.tenant.name_too_long", $"El nombre admite máximo {Tenant.NameMaxLength} caracteres.");

    public static readonly Error NameTaken =
        Error.Conflict("tenants.tenant.name_taken", "Ya existe un tenant con ese nombre.");

    public static readonly Error PlanNotFound =
        Error.Validation("tenants.plan.not_found", "El plan no existe.");
}

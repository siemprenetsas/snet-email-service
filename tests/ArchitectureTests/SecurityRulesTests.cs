using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
using Core.Infrastructure.Persistence;
using Core.Shared;
using Microsoft.EntityFrameworkCore;
using static ArchitectureTests.ArchitectureModel;

namespace ArchitectureTests;

// Reglas de multi-tenancy y autorización (ver skills `multitenancy`, `authorization` y `architecture-tests`).
public sealed class SecurityRulesTests
{
    // Funciones de plataforma auditadas que pueden omitir el filtro de tenant. Agregar una aquí exige revisión.
    private static readonly string[] IgnoreQueryFiltersAllowList = ["Core.Modules.Identity.PlatformQueries"];

    [Fact]
    public void IgnoreQueryFilters_IsOnlyUsedByTheAllowList()
    {
        var callers = TypesCalling("IgnoreQueryFilters").ToList();

        // Control del detector: la lista permitida sí lo usa; si no lo ve, la regla no estaría verificando nada.
        callers.ShouldContain(type => type.StartsWith(IgnoreQueryFiltersAllowList[0], StringComparison.Ordinal));
        var offenders = callers
            .Where(type => !IgnoreQueryFiltersAllowList.Any(allowed =>
                type == allowed || type.StartsWith(allowed + "+", StringComparison.Ordinal)
                || type.StartsWith(allowed + "/", StringComparison.Ordinal)))
            .ToList();

        offenders.ShouldBeEmpty("IgnoreQueryFilters() solo se permite en funciones de plataforma de la lista");
    }

    [Fact]
    public void Authorization_NeverChecksRoles()
    {
        var offenders = TypesCalling("IsInRole").Concat(TypesCalling("RequireRole")).ToList();

        offenders.ShouldBeEmpty("la autorización es por permiso, nunca por rol");
    }

    [Fact]
    public void Authorization_NeverUsesRolesOnAuthorizeAttributes()
    {
        var offenders = CoreAssembly.GetTypes()
            .SelectMany(type => type.GetMethods().Cast<System.Reflection.MemberInfo>().Prepend(type))
            .SelectMany(member => member.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false)
                .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
                .Where(attribute => !string.IsNullOrEmpty(attribute.Roles))
                .Select(_ => member.Name))
            .ToList();

        offenders.ShouldBeEmpty("[Authorize(Roles = ...)] está prohibido: usa permisos");
    }

    [Fact]
    public void TenantOwnedEntities_HaveTheTenantFilter()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=localhost").Options;
        using var db = new AppDbContext(options, new NoTenant());

        var tenantOwned = CoreAssembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(ITenantOwned).IsAssignableFrom(type))
            .ToList();

        tenantOwned.ShouldNotBeEmpty();
        foreach (Type type in tenantOwned)
        {
            var entityType = db.Model.FindEntityType(type);
            entityType.ShouldNotBeNull($"{type.Name} es ITenantOwned pero no está mapeada");
            entityType.FindDeclaredQueryFilter(AppDbContext.TenantFilter)
                .ShouldNotBeNull($"{type.Name} no tiene el filtro global de tenant");
        }
    }

    [Fact]
    public void Permissions_AreConstantsOfModuleContracts()
    {
        var permissionClasses = CoreAssembly.GetTypes()
            .Where(type => type.Name.EndsWith("Permissions", StringComparison.Ordinal) && type.IsClass
                && type.Name != "RolePermissions")
            .ToList();

        permissionClasses.ShouldNotBeEmpty();
        foreach (Type type in permissionClasses)
        {
            (type.Namespace ?? string.Empty).ShouldMatch(@"^Core\.Modules\.[A-Za-z]+\.Contracts$", $"{type.Name} debe vivir en Contracts/");
            foreach (var field in type.GetFields().Where(f => f.IsLiteral))
            {
                ((string)field.GetRawConstantValue()!).ShouldMatch(@"^[a-z]+(\.[a-z_]+){1,2}$",
                    $"{type.Name}.{field.Name} debe seguir <módulo>.<acción> o <módulo>.<recurso>.<acción>");
            }
        }
    }

    private static IEnumerable<string> TypesCalling(string methodName) =>
        Loaded.Types
            .Where(type => type.Dependencies.OfType<MethodCallDependency>()
                .Any(call => call.TargetMember.Name.StartsWith(methodName + "(", StringComparison.Ordinal)
                    || call.TargetMember.Name.StartsWith(methodName + "<", StringComparison.Ordinal)))
            .Select(type => type.FullName)
            .Distinct(StringComparer.Ordinal);

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;

        public Guid? UserId => null;

        public Guid? ImpersonatorId => null;

        public bool IsAuthenticated => false;

        public bool HasPermission(string permission) => false;
    }
}

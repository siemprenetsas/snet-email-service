using Core.Modules.Identity.Contracts;
using Core.Modules.Templates.Contracts;
using Core.Shared.Security;

namespace Core.Modules.Identity;

// Permisos que se pueden delegar a integraciones (API keys y conexiones OAuth) y el scope que exige cada uno.
// Agregar un permiso de un módulo a las integraciones implica declararlo aquí (y en el catálogo MCP del dominio).
internal static class IntegrationPermissions
{
    private static readonly Dictionary<string, string> Scopes = new(StringComparer.Ordinal)
    {
        [IdentityPermissions.IntegrationRead] = IntegrationScopes.Read,
        [TemplatesPermissions.Read] = IntegrationScopes.Read,
        [TemplatesPermissions.Write] = IntegrationScopes.Write,
    };

    public static IReadOnlyCollection<string> Delegable => Scopes.Keys;

    public static bool IsDelegable(string permission) => Scopes.ContainsKey(permission);

    public static string? ScopeOf(string permission) => Scopes.GetValueOrDefault(permission);

    // Permisos que habilitan los scopes concedidos, limitados a los que el usuario tiene.
    public static string[] Grant(IEnumerable<string> scopes, IEnumerable<string> userPermissions)
    {
        var granted = scopes.ToHashSet(StringComparer.Ordinal);
        return userPermissions
            .Where(p => Scopes.TryGetValue(p, out string? scope) && granted.Contains(scope))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }
}

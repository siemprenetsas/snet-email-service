namespace Core.Modules.Templates;

// Variables permitidas en las plantillas (ver skill `email-templates`). El modelo de render es un JSON con estas
// raíces; `custom` admite cualquier clave (variables del envío transaccional y campos propios de los contactos).
internal static class TemplateVariables
{
    public const string Contact = "contact";
    public const string Tenant = "tenant";
    public const string UnsubscribeUrl = "unsubscribe_url";
    public const string Custom = "custom";

    // Raíz → miembros permitidos. null: la raíz es un valor simple o admite cualquier miembro.
    private static readonly Dictionary<string, string[]?> Roots = new(StringComparer.Ordinal)
    {
        [Contact] = ["email", "first_name", "last_name"],
        [Tenant] = ["name"],
        [UnsubscribeUrl] = null,
        [Custom] = null,
    };

    // Variables que define el propio Liquid dentro de bucles.
    private static readonly HashSet<string> BuiltIns = new(StringComparer.Ordinal) { "forloop", "tablerowloop", "empty", "blank" };

    // Lista documentada para la UI, el prompt de MCP y los mensajes de error.
    public static readonly string[] Documented =
        ["contact.email", "contact.first_name", "contact.last_name", "tenant.name", "unsubscribe_url", "custom.<clave>"];

    public static bool IsBuiltIn(string root) => BuiltIns.Contains(root);

    // `path` es "raíz" o "raíz.miembro".
    public static bool IsKnown(string path)
    {
        string[] parts = path.Split('.', 2);
        if (!Roots.TryGetValue(parts[0], out string[]? members))
        {
            return false;
        }

        return parts.Length == 1 || members is null || members.Contains(parts[1], StringComparer.Ordinal);
    }
}

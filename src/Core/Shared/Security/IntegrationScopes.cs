namespace Core.Shared.Security;

// Scopes OAuth del recurso MCP (ver skill `authorization`). Cada permiso delegable a integraciones exige uno de
// ellos: el permiso efectivo de un agente es permisos del usuario ∩ permisos que habilitan sus scopes.
public static class IntegrationScopes
{
    // Consultas.
    public const string Read = "mcp:read";

    // Crear y editar.
    public const string Write = "mcp:write";

    // Envíos (reservado para F4 y F7).
    public const string Send = "mcp:send";

    public static readonly string[] All = [Read, Write, Send];
}

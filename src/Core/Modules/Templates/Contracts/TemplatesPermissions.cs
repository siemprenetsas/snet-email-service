namespace Core.Modules.Templates.Contracts;

// Permisos del módulo Templates. Ambos se pueden delegar a integraciones (ver IntegrationPermissions).
public static class TemplatesPermissions
{
    // Listar, consultar y previsualizar plantillas, versiones e imágenes.
    public const string Read = "templates.read";

    // Crear, editar borradores, publicar, archivar y subir imágenes.
    public const string Write = "templates.write";
}

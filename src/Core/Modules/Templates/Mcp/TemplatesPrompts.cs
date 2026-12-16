using System.ComponentModel;

using Core.Modules.Templates.Contracts;

using Microsoft.AspNetCore.Authorization;

using ModelContextProtocol.Server;

namespace Core.Modules.Templates.Mcp;

[McpServerPromptType]
internal sealed class TemplatesPrompts
{
    [McpServerPrompt(Name = "draft_template")]
    [Description("Guía para redactar una plantilla de email en Liquid con las variables y las reglas de la plataforma.")]
    [Authorize(Policy = TemplatesPermissions.Write)]
    public static string Draft(
        [Description("Qué debe lograr el correo (por ejemplo, dar la bienvenida a un cliente nuevo).")] string goal,
        [Description("Tono del texto (por ejemplo, cercano o formal).")] string? tone = null) =>
        $$$"""
        Redacta una plantilla de email para este objetivo: {{{goal}}}
        Tono: {{{(string.IsNullOrWhiteSpace(tone) ? "cercano y claro" : tone)}}}.

        Reglas de la plataforma:
        - Usa Liquid. Variables disponibles: {{{string.Join(", ", TemplateVariables.Documented)}}}. Bajo custom.* van los datos
          propios de cada envío (por ejemplo, custom.order_id); declara en los datos de ejemplo las que uses.
        - Incluye un enlace de baja con {{ unsubscribe_url }}: es obligatorio para usar la plantilla en campañas.
        - Sin scripts ni enlaces javascript:. No hay include, render ni archivos externos.
        - El HTML debe funcionar en clientes de correo: tablas para el diseño, estilos en línea y menos de 100 KB.
        - Las variables se escapan en el HTML; no uses el filtro raw con datos de contactos.
        - Entrega asunto, HTML, una versión en texto plano y unos datos de ejemplo en JSON.

        Luego crea el borrador con create_template, revisa render_template_preview y corrige los diagnósticos antes de
        proponer publicarla con publish_template.
        """;
}

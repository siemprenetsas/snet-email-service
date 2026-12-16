using System.Text.Json.Nodes;

using Core.Shared;

namespace Core.Modules.Templates.Contracts;

// Lo que otros módulos pueden hacer con las plantillas del tenant actual (F4 la usa para enviar).
public interface ITemplatesApi
{
    // Versión publicada vigente. Falla si la plantilla no existe, está archivada o nunca se publicó.
    Task<Result<PublishedTemplate>> GetPublishedAsync(Guid templateId, CancellationToken cancellationToken);

    // Renderiza una versión publicada con los datos de un destinatario.
    Task<Result<RenderedTemplate>> RenderAsync(Guid versionId, TemplateRenderModel model, CancellationToken cancellationToken);
}

public sealed record PublishedTemplate(Guid TemplateId, string Name, Guid VersionId, int Number);

public sealed record TemplateContact(string Email, string? FirstName, string? LastName);

// Datos de un render: `Custom` son las variables del envío (custom.*); el nombre del tenant lo pone el módulo.
public sealed record TemplateRenderModel(TemplateContact? Contact, string? UnsubscribeUrl, JsonObject? Custom);

public sealed record RenderedTemplate(string Subject, string Html, string? Text);

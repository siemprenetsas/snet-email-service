using System.Text.Json;
using System.Text.Json.Nodes;

using Core.Modules.Templates.Contracts;

namespace Core.Modules.Templates;

// Construye el modelo JSON del render (raíces de TemplateVariables). Nunca contiene objetos .NET.
internal static class TemplateModel
{
    public const int SampleDataMaxDepth = 10;

    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = false };
    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = SampleDataMaxDepth };

    // Vista previa: datos ficticios, el nombre real del tenant y, encima, los datos de ejemplo de la plantilla.
    public static JsonObject Preview(string tenantName, JsonObject? sample)
    {
        var model = new JsonObject
        {
            [TemplateVariables.Contact] = new JsonObject
            {
                ["email"] = "ana.perez@example.com",
                ["first_name"] = "Ana",
                ["last_name"] = "Pérez",
            },
            [TemplateVariables.Tenant] = new JsonObject { ["name"] = tenantName },
            [TemplateVariables.UnsubscribeUrl] = "#",
            [TemplateVariables.Custom] = new JsonObject(),
        };

        foreach (var (name, value) in sample ?? [])
        {
            if (model[name] is JsonObject target && value is JsonObject overrides)
            {
                foreach (var (member, memberValue) in overrides)
                {
                    target[member] = memberValue?.DeepClone();
                }
            }
            else
            {
                model[name] = value?.DeepClone();
            }
        }

        return model;
    }

    public static JsonObject ForRecipient(string tenantName, TemplateRenderModel input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var contact = new JsonObject();
        if (input.Contact is { } person)
        {
            contact["email"] = person.Email;
            contact["first_name"] = person.FirstName;
            contact["last_name"] = person.LastName;
        }

        return new JsonObject
        {
            [TemplateVariables.Contact] = contact,
            [TemplateVariables.Tenant] = new JsonObject { ["name"] = tenantName },
            [TemplateVariables.UnsubscribeUrl] = input.UnsubscribeUrl,
            [TemplateVariables.Custom] = input.Custom?.DeepClone() ?? new JsonObject(),
        };
    }

    // Los datos de ejemplo deben ser un objeto JSON de profundidad acotada.
    public static bool TryParseSample(string? json, out JsonObject? sample)
    {
        sample = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            return true;
        }

        try
        {
            sample = JsonNode.Parse(json, NodeOptions, DocumentOptions) as JsonObject;
            return sample is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

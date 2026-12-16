using System.Text.Json;
using System.Text.Json.Serialization;

using Core.Shared;
using Core.Shared.Http;

using FluentValidation;
using FluentValidation.Results;

using ModelContextProtocol.Protocol;

namespace Core.Infrastructure.Mcp;

// Resultados de las tools: el mismo JSON que la Api (camelCase y enums como texto) y errores legibles para el modelo.
// Las tools no pasan por el filtro de validación de los endpoints: validan con el mismo Validator antes del handler.
internal static class McpResults
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static CallToolResult Structured<T>(T value)
    {
        JsonElement content = JsonSerializer.SerializeToElement(value, Json);
        return new CallToolResult { StructuredContent = content, Content = [new TextContentBlock { Text = content.GetRawText() }] };
    }

    public static CallToolResult From<T>(Result<T> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsSuccess ? Structured(result.Value) : Failure(result.Error.Description);
    }

    public static CallToolResult Failure(string message) =>
        new() { IsError = true, Content = [new TextContentBlock { Text = message }] };

    // Null si la solicitud es válida; si no, un error con cada campo y su mensaje.
    public static async Task<CallToolResult?> ValidateAsync<T>(IValidator<T> validator, T request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ValidationResult result = await validator.ValidateAsync(request, cancellationToken);
        return result.IsValid
            ? null
            : Failure(string.Join(" ", ValidationFilter.ToErrorDictionary(result).Select(e => $"{e.Key}: {string.Join(" ", e.Value)}")));
    }
}

using Core.Shared.Http;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;

namespace Core.Infrastructure.Auth;

internal static class PublicDocument
{
    public static void AddPublicDocument(this IHostApplicationBuilder builder)
    {
        if (BuildTimeDocument.IsGenerating)
        {
            return;
        }

        builder.Services.AddOpenApi("public", options =>
        {
            options.ShouldInclude = api => api.ActionDescriptor.EndpointMetadata.OfType<PublicIntegration>().Any();
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "API pública de email";
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
                {
                    ["ApiKey"] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "sk_..." },
                };
                document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("ApiKey", document)] = [] }];
                return Task.CompletedTask;
            });
        });
    }
}
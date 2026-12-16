using System.Text.Json.Nodes;

using Core.Modules.Templates.Contracts;
using Core.Modules.Tenants.Contracts;
using Core.Shared;

namespace Core.Modules.Templates;

// Vista previa renderizada en el backend. Sin render (null) cuando hay errores de sintaxis, datos de ejemplo
// inválidos o el render falla; el motivo está en los diagnósticos. El HTML se muestra en un iframe con sandbox vacío.
public sealed record TemplatePreview(string? Subject, string? Html, string? Text, IReadOnlyList<TemplateDiagnostic> Diagnostics);

// Renderiza con los datos de ejemplo: un contacto ficticio, el nombre real del tenant y los datos de la plantilla.
internal sealed class TemplatePreviewRenderer(TemplateEngine engine, ITenantContext tenant, ITenantsApi tenants)
{
    public async Task<TemplatePreview> RenderAsync(TemplateContent content, string? sampleData, CancellationToken cancellationToken)
    {
        TemplateAnalysis analysis = TemplateEngine.Analyze(content);
        List<TemplateDiagnostic> diagnostics = [.. analysis.Diagnostics];
        if (analysis.Compiled is null)
        {
            return new TemplatePreview(null, null, null, diagnostics);
        }

        if (!TemplateModel.TryParseSample(sampleData, out JsonObject? sample))
        {
            diagnostics.Add(new TemplateDiagnostic(DiagnosticSeverity.Error, TemplatePart.SampleData, TemplateDiagnosticCodes.SampleData,
                $"Los datos de ejemplo deben ser un objeto JSON con hasta {TemplateModel.SampleDataMaxDepth} niveles."));
            return new TemplatePreview(null, null, null, diagnostics);
        }

        string tenantName = tenant.TenantId is Guid tenantId ? (await tenants.GetAsync(tenantId, cancellationToken))?.Name ?? string.Empty : string.Empty;
        Result<RenderedTemplate> rendered =
            await engine.RenderAsync(analysis.Compiled, TemplateModel.Preview(tenantName, sample), cancellationToken);
        if (rendered.IsFailure)
        {
            diagnostics.Add(new TemplateDiagnostic(DiagnosticSeverity.Error, TemplatePart.Html, TemplateDiagnosticCodes.RenderFailed,
                rendered.Error.Description));
            return new TemplatePreview(null, null, null, diagnostics);
        }

        return new TemplatePreview(rendered.Value.Subject, rendered.Value.Html, rendered.Value.Text, diagnostics);
    }
}

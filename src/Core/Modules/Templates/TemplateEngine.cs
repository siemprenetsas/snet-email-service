using System.ComponentModel;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.Unicode;

using Core.Modules.Templates.Contracts;
using Core.Shared;

using Fluid;

namespace Core.Modules.Templates;

// Motor de plantillas de usuario en sandbox (ver skill `email-templates` y la guía de seguridad de Fluid):
//  - Opciones compartidas e inmutables con límites de recursión, pasos, salida y colecciones.
//  - Sin file provider: include, render y from no leen nada (además se marcan como no admitidas).
//  - El modelo es JSON (JsonObject): ningún objeto .NET entra al TemplateContext, así que no hay miembros CLR
//    que registrar ni exponer.
//  - Un TemplateContext nuevo por parte y por render, con un plazo propio además del token de la petición.
//  - El HTML codifica las variables (datos de contactos: de terceros); asunto y texto se renderizan literales.
internal sealed partial class TemplateEngine
{
    public static readonly TimeSpan RenderTimeout = TimeSpan.FromSeconds(2);

    // Gmail recorta los mensajes de más de 102 KB.
    public const int ClippingThreshold = 100 * 1024;

    private static readonly FluidParser Parser = new();
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    private readonly TemplateOptions _options;

    public TemplateEngine(TimeProvider clock)
    {
        _options = new TemplateOptionsBuilder()
            .WithMaxRecursion(20)
            .WithMaxSteps(100_000)
            .WithMaxOutputSize(1_000_000)
            .WithMaxCollectionSize(10_000)
            .WithCultureInfo(CultureInfo.GetCultureInfo("es-CO"))
            .WithTimeZone(TimeZoneInfo.Utc)
            .WithNow(clock.GetUtcNow)
            .Build();
    }

    // Parsea y analiza el contenido. Con errores de sintaxis no hay plantilla compilada.
    public static TemplateAnalysis Analyze(TemplateContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        List<TemplateDiagnostic> diagnostics = [];
        var variables = new SortedSet<string>(StringComparer.Ordinal);

        IFluidTemplate? subject = ParsePart(TemplatePart.Subject, content.Subject, diagnostics, variables);
        IFluidTemplate? html = ParsePart(TemplatePart.Html, content.Html, diagnostics, variables);
        IFluidTemplate? text = string.IsNullOrWhiteSpace(content.Text) ? null : ParsePart(TemplatePart.Text, content.Text, diagnostics, variables);

        CheckContent(content, variables, diagnostics);
        bool syntaxOk = !diagnostics.Any(d => d.IsSyntax);
        CompiledTemplate? compiled = syntaxOk ? new CompiledTemplate(subject!, html!, text) : null;
        return new TemplateAnalysis(diagnostics, variables.ToArray(), compiled);
    }

    public async Task<Result<RenderedTemplate>> RenderAsync(CompiledTemplate template, JsonObject model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RenderTimeout);
        try
        {
            string subject = await RenderPartAsync(template.Subject, model, NullEncoder.Default, false, timeout.Token);
            string html = await RenderPartAsync(template.Html, model, Html, true, timeout.Token);
            string? text = template.Text is null ? null : await RenderPartAsync(template.Text, model, NullEncoder.Default, false, timeout.Token);

            // El asunto va en una cabecera: nunca lleva saltos de línea.
            return new RenderedTemplate(LineBreaks().Replace(subject, " ").Trim(), html, text);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return TemplateErrors.RenderFailed("La plantilla tardó demasiado en renderizarse.");
        }
        catch (Exception exception) when (exception is FluidException or InvalidOperationException)
        {
            // Límites del sandbox (pasos, salida, recursión, colecciones) o un error en tiempo de ejecución.
            return TemplateErrors.RenderFailed(exception.Message);
        }
    }

    private async Task<string> RenderPartAsync(IFluidTemplate template, JsonObject model, TextEncoder encoder, bool isHtml,
        CancellationToken cancellationToken)
    {
        var context = new TemplateContext(_options, StringComparer.Ordinal) { CancellationToken = cancellationToken };
        foreach (var (name, value) in model)
        {
            if (value is not null)
            {
                context.SetValue(name, value.DeepClone());
            }
        }

        return await template.RenderAsync(context, encoder, isHtml);
    }

    private static IFluidTemplate? ParsePart(TemplatePart part, string source, List<TemplateDiagnostic> diagnostics, SortedSet<string> variables)
    {
        IFluidTemplate template;
        try
        {
            template = Parser.Parse(source);
        }
        catch (ParseException exception)
        {
            diagnostics.Add(new TemplateDiagnostic(DiagnosticSeverity.Error, part, TemplateDiagnosticCodes.Syntax,
                $"Error de sintaxis Liquid: {exception.Message}", exception.Position?.Line, exception.Position?.Column));
            return null;
        }

        var (used, unsupported) = TemplateAnalyzer.Analyze(template);
        foreach (string path in used)
        {
            variables.Add(path);
            if (!TemplateVariables.IsKnown(path))
            {
                var (line, column) = Locate(source, path);
                diagnostics.Add(new TemplateDiagnostic(DiagnosticSeverity.Warning, part, TemplateDiagnosticCodes.UnknownVariable,
                    $"La variable «{path}» no existe. Usa {string.Join(", ", TemplateVariables.Documented)}.", line, column));
            }
        }

        foreach (string tag in unsupported)
        {
            var (line, column) = Locate(source, tag);
            diagnostics.Add(new TemplateDiagnostic(DiagnosticSeverity.Warning, part, TemplateDiagnosticCodes.UnsupportedTag,
                $"La etiqueta «{tag}» no está disponible en las plantillas.", line, column));
        }

        return template;
    }

    private static void CheckContent(TemplateContent content, SortedSet<string> variables, List<TemplateDiagnostic> diagnostics)
    {
        foreach (Match match in ForbiddenHtml().Matches(content.Html))
        {
            var (line, column) = Position(content.Html, match.Index);
            diagnostics.Add(new TemplateDiagnostic(DiagnosticSeverity.Error, TemplatePart.Html, TemplateDiagnosticCodes.ForbiddenContent,
                "Los correos no pueden incluir scripts ni enlaces javascript:.", line, column));
        }

        if (content.Html.Length > ClippingThreshold)
        {
            diagnostics.Add(new TemplateDiagnostic(DiagnosticSeverity.Warning, TemplatePart.Html, TemplateDiagnosticCodes.Size,
                "El HTML supera los 100 KB: Gmail recorta los mensajes de más de 102 KB."));
        }

        if (!variables.Contains(TemplateVariables.UnsubscribeUrl))
        {
            diagnostics.Add(new TemplateDiagnostic(DiagnosticSeverity.Warning, TemplatePart.Html, TemplateDiagnosticCodes.MissingUnsubscribe,
                "La plantilla no incluye {{ unsubscribe_url }}. Será obligatorio para usarla en campañas."));
        }
    }

    // Primera aparición de un texto en la fuente (línea y columna desde 1), para señalarlo en el editor.
    private static (int? Line, int? Column) Locate(string source, string needle)
    {
        int index = source.IndexOf(needle, StringComparison.Ordinal);
        return index < 0 ? (null, null) : Position(source, index);
    }

    private static (int? Line, int? Column) Position(string source, int index)
    {
        int line = 1;
        int lineStart = 0;
        for (int i = 0; i < index; i++)
        {
            if (source[i] == '\n')
            {
                line++;
                lineStart = i + 1;
            }
        }

        return (line, index - lineStart + 1);
    }

    [GeneratedRegex(@"<\s*script\b|javascript\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ForbiddenHtml();

    [GeneratedRegex(@"[\r\n]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LineBreaks();
}

// Plantilla parseada de las tres partes. Inmutable: HybridCache puede reutilizar la instancia en memoria (L1)
// sin serializarla (ver skill `caching`).
[ImmutableObject(true)]
internal sealed class CompiledTemplate(IFluidTemplate subject, IFluidTemplate html, IFluidTemplate? text)
{
    public IFluidTemplate Subject { get; } = subject;

    public IFluidTemplate Html { get; } = html;

    public IFluidTemplate? Text { get; } = text;
}

internal sealed record TemplateAnalysis(IReadOnlyList<TemplateDiagnostic> Diagnostics, string[] Variables, CompiledTemplate? Compiled)
{
    public IEnumerable<TemplateDiagnostic> SyntaxErrors => Diagnostics.Where(d => d.IsSyntax);

    // Al publicar, las variables desconocidas y las etiquetas no admitidas también bloquean.
    public IReadOnlyList<TemplateDiagnostic> PublishBlockers => Diagnostics
        .Where(d => d.Severity == DiagnosticSeverity.Error ||
            d.Code is TemplateDiagnosticCodes.UnknownVariable or TemplateDiagnosticCodes.UnsupportedTag)
        .Select(d => d with { Severity = DiagnosticSeverity.Error })
        .ToList();
}

using System.Text.Json.Nodes;

using Core.Modules.Templates;
using Core.Modules.Templates.Contracts;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace UnitTests.Modules.Templates;

public sealed class TemplateEngineTests
{
    private static readonly TemplateEngine Engine = new(new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero)));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TemplateContent Content(string html, string subject = "Hola", string? text = null) =>
        new(subject, html, text, null);

    private static async Task<RenderedTemplate> RenderAsync(TemplateContent content, JsonObject? sample = null)
    {
        TemplateAnalysis analysis = TemplateEngine.Analyze(content);
        analysis.Compiled.ShouldNotBeNull();
        var result = await Engine.RenderAsync(analysis.Compiled, TemplateModel.Preview("Acme", sample), Ct);
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Description : null);
        return result.Value;
    }

    [Fact]
    public void Analyze_ReportsSyntaxErrorsWithLineAndColumn()
    {
        TemplateAnalysis analysis = TemplateEngine.Analyze(Content("<p>Hola</p>\n<p>{% if contact.first_name %}</p>"));

        analysis.Compiled.ShouldBeNull();
        TemplateDiagnostic error = analysis.SyntaxErrors.Single();
        error.Part.ShouldBe(TemplatePart.Html);
        error.Line.ShouldBe(2);
        error.Column.ShouldNotBeNull();
    }

    [Fact]
    public void Analyze_CollectsVariablesWithoutLocals()
    {
        const string html = """
            {% assign saludo = 'Hola' %}{{ saludo }} {{ contact.first_name | upcase }}
            {% for item in custom.items %}{{ item.name }} {{ forloop.index }}{% endfor %}
            {% capture pie %}{{ tenant.name }}{% endcapture %}{{ pie }}
            <a href="{{ unsubscribe_url }}">Salir</a>
            """;

        TemplateAnalysis analysis = TemplateEngine.Analyze(Content(html, "{{ custom.order_id }}"));

        analysis.Variables.ShouldBe(["contact.first_name", "custom.items", "custom.order_id", "tenant.name", "unsubscribe_url"]);
        analysis.Diagnostics.ShouldBeEmpty();
        analysis.PublishBlockers.ShouldBeEmpty();
    }

    [Fact]
    public void Analyze_WarnsUnknownVariablesAndBlocksThemOnPublish()
    {
        TemplateAnalysis analysis = TemplateEngine.Analyze(Content("{{ contact.phone }} {{ password }} {{ unsubscribe_url }}"));

        var unknown = analysis.Diagnostics.Where(d => d.Code == TemplateDiagnosticCodes.UnknownVariable).ToList();
        unknown.Count.ShouldBe(2);
        unknown.ShouldAllBe(d => d.Severity == DiagnosticSeverity.Warning);
        unknown[0].Line.ShouldBe(1);
        analysis.Compiled.ShouldNotBeNull();
        analysis.PublishBlockers.Count.ShouldBe(2);
        analysis.PublishBlockers.ShouldAllBe(d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Analyze_FlagsFileTagsScriptsAndMissingUnsubscribe()
    {
        TemplateAnalysis analysis = TemplateEngine.Analyze(
            Content("{% include 'secreto' %}<SCRIPT>alert(1)</SCRIPT><a href=\"JavaScript:x\">x</a>"));

        analysis.Diagnostics.ShouldContain(d => d.Code == TemplateDiagnosticCodes.UnsupportedTag);
        analysis.Diagnostics.Count(d => d.Code == TemplateDiagnosticCodes.ForbiddenContent).ShouldBe(2);
        analysis.Diagnostics.ShouldContain(d => d.Code == TemplateDiagnosticCodes.MissingUnsubscribe && d.Severity == DiagnosticSeverity.Warning);
        analysis.PublishBlockers.Count.ShouldBe(3);
    }

    // Ubicar cada diagnóstico recorre la fuente: con miles de ellos el análisis costaba segundos de CPU.
    [Fact]
    public void Analyze_CapsLocatedDiagnosticsAndSummarizesTheRest()
    {
        int count = TemplateEngine.MaxLocatedDiagnostics + 30;
        string html = string.Concat(Enumerable.Range(0, count).Select(i => $"{{{{ v{i} }}}}<script>")) + "{{ unsubscribe_url }}";

        TemplateAnalysis analysis = TemplateEngine.Analyze(Content(html));

        foreach (string code in new[] { TemplateDiagnosticCodes.UnknownVariable, TemplateDiagnosticCodes.ForbiddenContent })
        {
            var found = analysis.Diagnostics.Where(d => d.Code == code).ToList();
            found.Count.ShouldBe(TemplateEngine.MaxLocatedDiagnostics + 1);
            found.Take(TemplateEngine.MaxLocatedDiagnostics).ShouldAllBe(d => d.Line == 1 && d.Column != null);
            found[^1].Line.ShouldBeNull();
            found[^1].Message.ShouldContain("30");
        }

        analysis.Variables.Length.ShouldBe(count + 1);
        analysis.PublishBlockers.Count.ShouldBe(2 * (TemplateEngine.MaxLocatedDiagnostics + 1));
    }

    [Fact]
    public void Analyze_DeepNestingIsASyntaxErrorWithoutTheSource()
    {
        string html = string.Concat(Enumerable.Repeat("{% if a %}", 300)) + "x" + string.Concat(Enumerable.Repeat("{% endif %}", 300));

        TemplateAnalysis analysis = TemplateEngine.Analyze(Content(html));

        analysis.Compiled.ShouldBeNull();
        TemplateDiagnostic error = analysis.SyntaxErrors.Single();
        error.Message.ShouldNotContain("{% if a %}");
        error.Message.Length.ShouldBeLessThan(400);
    }

    [Fact]
    public void Analyze_RejectsPartsWithTooManyTagsBeforeParsing()
    {
        string html = string.Concat(Enumerable.Repeat("{{ x }}", TemplateEngine.MaxTags + 1));

        TemplateAnalysis analysis = TemplateEngine.Analyze(Content(html, subject: "{{ y }}"));

        analysis.Compiled.ShouldBeNull();
        TemplateDiagnostic error = analysis.SyntaxErrors.Single();
        error.Part.ShouldBe(TemplatePart.Html);
        error.Message.ShouldContain("5.000");
        analysis.Variables.ShouldBe(["y"]);
    }

    [Fact]
    public async Task Render_EncodesVariablesInHtmlButNotInTextOrSubject()
    {
        var sample = new JsonObject { ["contact"] = new JsonObject { ["first_name"] = "<b>Ana</b> & Co" } };

        RenderedTemplate rendered = await RenderAsync(
            Content("<p>{{ contact.first_name }}</p><p>{{ contact.first_name | raw }}</p>", "Hola {{ contact.first_name }}",
                "Hola {{ contact.first_name }}"),
            sample);

        rendered.Html.ShouldBe("<p>&lt;b&gt;Ana&lt;/b&gt; &amp; Co</p><p><b>Ana</b> & Co</p>");
        rendered.Text.ShouldBe("Hola <b>Ana</b> & Co");
        rendered.Subject.ShouldBe("Hola <b>Ana</b> & Co");
    }

    [Fact]
    public async Task Render_KeepsAccentsAndFlattensTheSubject()
    {
        var sample = new JsonObject { ["custom"] = new JsonObject { ["linea"] = "uno\r\ndos" } };

        RenderedTemplate rendered = await RenderAsync(Content("<p>{{ tenant.name }} · Pérez ñandú</p>", "{{ custom.linea }}"), sample);

        rendered.Html.ShouldBe("<p>Acme · Pérez ñandú</p>");
        rendered.Subject.ShouldBe("uno dos");
        rendered.Text.ShouldBeNull();
    }

    [Fact]
    public async Task Render_UnknownMembersAreEmptyAndNoClrMembersLeak()
    {
        RenderedTemplate rendered = await RenderAsync(
            Content("[{{ contact.phone }}][{{ contact.GetType }}][{{ tenant.name.Length }}][{{ custom }}]"));

        // `custom` vacío se imprime como el objeto JSON vacío: el modelo es JSON y no tiene miembros .NET.
        rendered.Html.ShouldBe("[][][][{}]");
    }

    [Theory]
    [InlineData("{% for i in (1..10000000) %}x{% endfor %}")]
    [InlineData("{% assign s = 'xxxxxxxxxx' %}{% for i in (1..9999) %}{% for j in (1..9999) %}{{ s }}{% endfor %}{% endfor %}")]
    public async Task Render_StopsRunawayTemplatesWithAnError(string html)
    {
        TemplateAnalysis analysis = TemplateEngine.Analyze(Content(html));

        var result = await Engine.RenderAsync(analysis.Compiled!, TemplateModel.Preview("Acme", null), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("templates.render.failed");
    }

    [Fact]
    public async Task Render_UsesTheTimeProviderForNow()
    {
        RenderedTemplate rendered = await RenderAsync(Content("{{ 'now' | date: '%Y-%m-%d' }}"));

        rendered.Html.ShouldBe("2026-12-15");
    }

    [Fact]
    public void Sample_MustBeABoundedJsonObject()
    {
        TemplateModel.TryParseSample(null, out JsonObject? empty).ShouldBeTrue();
        empty.ShouldBeNull();
        TemplateModel.TryParseSample("""{"custom":{"a":1}}""", out JsonObject? sample).ShouldBeTrue();
        sample!["custom"]!["a"]!.GetValue<int>().ShouldBe(1);
        TemplateModel.TryParseSample("[1,2]", out _).ShouldBeFalse();
        TemplateModel.TryParseSample("{nope", out _).ShouldBeFalse();
        string deep = string.Concat(Enumerable.Repeat("{\"a\":", 12)) + "1" + new string('}', 12);
        TemplateModel.TryParseSample(deep, out _).ShouldBeFalse();
    }

    [Fact]
    public void Preview_MergesSampleOverDefaults()
    {
        var sample = new JsonObject { ["contact"] = new JsonObject { ["first_name"] = "Luis" }, ["unsubscribe_url"] = "https://x" };

        JsonObject model = TemplateModel.Preview("Acme", sample);

        model["contact"]!["first_name"]!.GetValue<string>().ShouldBe("Luis");
        model["contact"]!["last_name"]!.GetValue<string>().ShouldBe("Pérez");
        model["tenant"]!["name"]!.GetValue<string>().ShouldBe("Acme");
        model["unsubscribe_url"]!.GetValue<string>().ShouldBe("https://x");
    }
}

public sealed class CompiledTemplateCacheTests
{
    // Riesgo 3 del plan: HybridCache debe reutilizar la instancia inmutable sin serializarla (no hay L2).
    [Fact]
    public async Task HybridCache_ReusesTheCompiledTemplateInstance()
    {
        var collection = new ServiceCollection();
        collection.AddHybridCache();
        await using ServiceProvider services = collection.BuildServiceProvider();
        var cache = services.GetRequiredService<HybridCache>();
        var options = new HybridCacheEntryOptions { Flags = HybridCacheEntryFlags.DisableDistributedCache };
        int compilations = 0;

        async Task<CompiledTemplate> GetAsync() => await cache.GetOrCreateAsync("templates:compiled:t:v", _ =>
        {
            compilations++;
            return ValueTask.FromResult(TemplateEngine.Analyze(new TemplateContent("Hola", "<p>Hola</p>", null, null)).Compiled!);
        }, options, cancellationToken: TestContext.Current.CancellationToken);

        CompiledTemplate first = await GetAsync();
        CompiledTemplate second = await GetAsync();

        second.ShouldBeSameAs(first);
        compilations.ShouldBe(1);
    }
}

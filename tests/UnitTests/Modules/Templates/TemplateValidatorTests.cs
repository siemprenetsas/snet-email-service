using Core.Modules.Templates;

namespace UnitTests.Modules.Templates;

public sealed class TemplateValidatorTests
{
    private const string Html = "<p>Hola {{ contact.first_name }}</p>";

    [Fact]
    public void Create_WithValidContent_IsValid() =>
        new CreateTemplate.Validator().Validate(Create()).IsValid.ShouldBeTrue();

    [Fact]
    public void Create_WithSyntaxErrors_FailsOnEachPartWithPosition()
    {
        var result = new CreateTemplate.Validator().Validate(
            Create() with { Subject = "Hola {{ ", Html = "<p>\n{% if %}</p>", Text = "{% for %}" });

        result.Errors.Single(e => e.PropertyName == "Subject").ErrorMessage.ShouldStartWith("Asunto, línea 1, columna");
        result.Errors.Single(e => e.PropertyName == "Html").ErrorMessage.ShouldStartWith("HTML, línea 2, columna");
        result.Errors.Single(e => e.PropertyName == "Text").ErrorMessage.ShouldStartWith("Texto, línea 1, columna");
    }

    [Theory]
    [InlineData("[1, 2]")]
    [InlineData("{ no es json")]
    [InlineData("\"texto\"")]
    public void Create_WithSampleDataThatIsNotAnObject_FailsOnSampleData(string sample) =>
        new CreateTemplate.Validator().Validate(Create() with { SampleData = sample }).Errors
            .ShouldContain(e => e.PropertyName == "SampleData");

    [Fact]
    public void Create_WithSampleDataTooDeep_FailsOnSampleData()
    {
        string deep = string.Concat(Enumerable.Repeat("{\"a\":", 12)) + "1" + new string('}', 12);

        new CreateTemplate.Validator().Validate(Create() with { SampleData = deep }).Errors
            .ShouldContain(e => e.PropertyName == "SampleData");
    }

    [Fact]
    public void Create_WithOversizedParts_FailsOnLengthBeforeParsing()
    {
        var result = new CreateTemplate.Validator().Validate(Create() with
        {
            Name = new string('n', Template.NameMaxLength + 1),
            Subject = new string('s', TemplateContent.SubjectMaxLength + 1),
            Html = new string('h', TemplateContent.HtmlMaxLength + 1),
        });

        result.Errors.Select(e => e.PropertyName).ShouldBe(["Name", "Subject", "Html"], ignoreOrder: true);
    }

    [Fact]
    public void Update_WithoutRevision_FailsOnRevision() =>
        new UpdateTemplate.Validator().Validate(new UpdateTemplate.Request(0, "Bienvenida", null, "Hola", Html, null, null))
            .Errors.ShouldContain(e => e.PropertyName == "Revision");

    [Fact]
    public void SourcePreview_AcceptsInvalidSyntaxAndSampleData_ButNotOversizedContent()
    {
        var validator = new PreviewTemplateSource.Validator();

        validator.Validate(new PreviewTemplateSource.Request("", "{% if %}", null, "{ no es json")).IsValid.ShouldBeTrue();
        validator.Validate(new PreviewTemplateSource.Request("", new string('h', TemplateContent.HtmlMaxLength + 1), null, null))
            .Errors.ShouldContain(e => e.PropertyName == "Html");
    }

    [Theory]
    [InlineData("active", true)]
    [InlineData("archived", true)]
    [InlineData("all", true)]
    [InlineData(null, true)]
    [InlineData("Active", false)]
    [InlineData("deleted", false)]
    public void List_AcceptsOnlyKnownStatusFilters(string? status, bool valid) =>
        new ListTemplates.Validator().Validate(new ListTemplates.Request(null, status, null, null)).IsValid.ShouldBe(valid);

    private static CreateTemplate.Request Create() =>
        new("Bienvenida", null, "Hola {{ contact.first_name }}", Html, "Hola", """{"custom":{"order":"A-1"}}""");
}

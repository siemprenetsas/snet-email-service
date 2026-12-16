using Core.Modules.Templates;

namespace UnitTests.Modules.Templates;

public sealed class TemplateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly TemplateContent Content = new("Hola {{ contact.first_name }}", "<p>Hola</p>", null, null);

    private static (Template Template, TemplateVersion Draft) Create() =>
        Template.Create("Bienvenida", null, Content, ["contact.first_name"]).Value;

    [Fact]
    public void Create_StartsWithDraftOneAndRevisionOne()
    {
        var (template, draft) = Create();

        template.Name.ShouldBe("Bienvenida");
        template.Status.ShouldBe(TemplateStatus.Active);
        template.Revision.ShouldBe(1);
        template.DraftVersionId.ShouldBe(draft.Id);
        template.PublishedVersionId.ShouldBeNull();
        draft.Number.ShouldBe(1);
        draft.IsDraft.ShouldBeTrue();
        draft.TemplateId.ShouldBe(template.Id);
        draft.Variables.ShouldBe(["contact.first_name"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RequiresName(string name) =>
        Template.Create(name, null, Content, []).Error.ShouldBe(TemplateErrors.NameRequired);

    [Fact]
    public void Create_RejectsLongName() =>
        Template.Create(new string('a', Template.NameMaxLength + 1), null, Content, []).Error.ShouldBe(TemplateErrors.NameTooLong);

    [Fact]
    public void SaveDraft_UpdatesTheCurrentDraft()
    {
        var (template, draft) = Create();

        var saved = template.SaveDraft(draft, Content with { Html = "<p>Nuevo</p>" }, []);

        saved.Value.ShouldBeSameAs(draft);
        draft.Html.ShouldBe("<p>Nuevo</p>");
        template.Revision.ShouldBe(2);
        template.EnsureRevision(1).Error.ShouldBe(TemplateErrors.Stale);
        template.EnsureRevision(2).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Publish_FreezesTheDraftAndNextEditCreatesANewVersion()
    {
        var (template, draft) = Create();
        Guid user = Guid.NewGuid();

        template.Publish(draft, Now, user).IsSuccess.ShouldBeTrue();

        draft.IsDraft.ShouldBeFalse();
        draft.PublishedAt.ShouldBe(Now);
        draft.PublishedBy.ShouldBe(user);
        template.PublishedVersionId.ShouldBe(draft.Id);
        template.PublishedNumber.ShouldBe(1);
        template.DraftVersionId.ShouldBeNull();
        draft.Update(Content, []).Error.ShouldBe(TemplateErrors.VersionNotDraft);

        TemplateVersion second = template.SaveDraft(null, Content with { Subject = "v2" }, []).Value;
        second.Number.ShouldBe(2);
        second.ShouldNotBeSameAs(draft);
        template.DraftVersionId.ShouldBe(second.Id);
        template.PublishedVersionId.ShouldBe(draft.Id);
    }

    [Fact]
    public void Publish_WithoutDraftFails()
    {
        var (template, draft) = Create();
        template.Publish(draft, Now, null);

        template.Publish(draft, Now, null).Error.ShouldBe(TemplateErrors.NoDraft);
    }

    [Fact]
    public void SaveDraft_RequiresTheCurrentDraftWhenOneExists()
    {
        var (template, _) = Create();

        template.SaveDraft(null, Content, []).Error.ShouldBe(TemplateErrors.NoDraft);
    }

    [Fact]
    public void DiscardDraft_KeepsNumbersAndCannotDiscardTheOnlyDraft()
    {
        var (template, first) = Create();
        template.DiscardDraft(first).Error.ShouldBe(TemplateErrors.OnlyDraft);

        template.Publish(first, Now, null);
        TemplateVersion second = template.SaveDraft(null, Content, []).Value;
        template.DiscardDraft(second).IsSuccess.ShouldBeTrue();
        template.DraftVersionId.ShouldBeNull();

        template.SaveDraft(null, Content, []).Value.Number.ShouldBe(3);
    }

    [Fact]
    public void RestoreVersion_CopiesAPublishedVersionIntoTheDraft()
    {
        var (template, first) = Create();
        template.Publish(first, Now, null);
        TemplateVersion second = template.SaveDraft(null, Content with { Subject = "Otro" }, []).Value;

        var restored = template.RestoreVersion(first, second, ["contact.first_name"]);

        restored.Value.ShouldBeSameAs(second);
        second.Subject.ShouldBe(first.Subject);
        template.RestoreVersion(second, second, []).Error.ShouldBe(TemplateErrors.VersionNotPublished);
    }

    [Fact]
    public void Archive_BlocksChangesUntilUnarchived()
    {
        var (template, draft) = Create();

        template.Archive(Now).IsSuccess.ShouldBeTrue();
        template.ArchivedAt.ShouldBe(Now);
        template.Archive(Now).Error.ShouldBe(TemplateErrors.Archived);
        template.SaveDraft(draft, Content, []).Error.ShouldBe(TemplateErrors.Archived);
        template.Publish(draft, Now, null).Error.ShouldBe(TemplateErrors.Archived);
        template.Rename("Otro", null).Error.ShouldBe(TemplateErrors.Archived);

        template.Unarchive().IsSuccess.ShouldBeTrue();
        template.Unarchive().Error.ShouldBe(TemplateErrors.NotArchived);
        template.Publish(draft, Now, null).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Asset_KeepsOnlyTheDisplayFileName()
    {
        var asset = TemplateAsset.Create("templates/2026/12/abc.png", new Uri("https://cdn.example.com/templates/2026/12/abc.png"),
            "../../C:\\fotos/logo.png", "image/png", 10);

        asset.FileName.ShouldBe("logo.png");
        asset.Archive(Now).IsSuccess.ShouldBeTrue();
        asset.Archive(Now).IsFailure.ShouldBeTrue();
    }
}

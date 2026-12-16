using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Core.Modules.Templates;

internal sealed class TemplateConfiguration : IEntityTypeConfiguration<Template>
{
    public void Configure(EntityTypeBuilder<Template> builder)
    {
        builder.ToTable("templates");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Name).HasMaxLength(Template.NameMaxLength).IsRequired();
        builder.Property(t => t.Description).HasMaxLength(Template.DescriptionMaxLength);
        builder.HasIndex(t => new { t.TenantId, t.Name }).IsUnique();
        builder.HasIndex(t => new { t.TenantId, t.Status, t.Id });
        builder.Ignore(t => t.IsArchived);
    }
}

internal sealed class TemplateVersionConfiguration : IEntityTypeConfiguration<TemplateVersion>
{
    public void Configure(EntityTypeBuilder<TemplateVersion> builder)
    {
        builder.ToTable("template_versions");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Subject).HasMaxLength(TemplateContent.SubjectMaxLength).IsRequired();
        builder.Property(v => v.Html).IsRequired();
        // Texto y no jsonb: se devuelve tal como la persona lo escribió (jsonb reordena las claves y el formato).
        builder.HasOne<Template>().WithMany().HasForeignKey(v => v.TemplateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.TenantId, v.TemplateId, v.Number }).IsUnique();

        // Un solo borrador por plantilla.
        builder.HasIndex(v => v.TemplateId).IsUnique().HasFilter("status = 'Draft'").HasDatabaseName("ux_template_versions_draft");
        builder.Ignore(v => v.IsDraft);
        builder.Ignore(v => v.Content);
    }
}

internal sealed class TemplateAssetConfiguration : IEntityTypeConfiguration<TemplateAsset>
{
    public void Configure(EntityTypeBuilder<TemplateAsset> builder)
    {
        builder.ToTable("template_assets");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.StorageKey).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Url).HasMaxLength(500).IsRequired();
        builder.Property(a => a.FileName).HasMaxLength(TemplateAsset.FileNameMaxLength).IsRequired();
        builder.Property(a => a.ContentType).HasMaxLength(50).IsRequired();
        builder.HasIndex(a => a.StorageKey).IsUnique();
        builder.HasIndex(a => new { a.TenantId, a.Id });
    }
}

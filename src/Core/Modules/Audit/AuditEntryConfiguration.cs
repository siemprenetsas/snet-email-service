using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Core.Modules.Audit;

// La tabla la crea la migración con SQL (PARTITION BY RANGE): EF Core no crea tablas particionadas.
internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public const string TableName = "audit_entries";

    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable(TableName, table => table.ExcludeFromMigrations());
        builder.HasKey(e => new { e.Id, e.OccurredAt });
        builder.Property(e => e.Action).HasMaxLength(150).IsRequired();
        builder.Property(e => e.EntityType).HasMaxLength(150);
        builder.Property(e => e.Data).HasColumnType("jsonb");
        builder.Property(e => e.Ip).HasMaxLength(64);
        builder.Property(e => e.CorrelationId).HasMaxLength(64);
    }
}

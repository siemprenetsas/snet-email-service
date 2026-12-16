using Core.Shared;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Core.Infrastructure.Mcp;

internal sealed class McpWork : Entity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public required string Owner { get; init; }
    public string State { get; set; } = string.Empty;
    public DateTimeOffset? CompletedAt { get; set; }
}

internal sealed class McpWorkConfiguration : IEntityTypeConfiguration<McpWork>
{
    public void Configure(EntityTypeBuilder<McpWork> builder)
    {
        builder.ToTable("mcp_tasks");
        builder.HasIndex(t => new { t.TenantId, t.Owner, t.Id });
        builder.HasIndex(t => new { t.TenantId, t.CompletedAt });
        builder.Property(t => t.State).HasColumnType("jsonb");
    }
}
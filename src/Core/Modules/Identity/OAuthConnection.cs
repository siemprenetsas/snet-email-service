using Core.Shared;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Core.Modules.Identity;

internal sealed class OAuthConnection : AuditableEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public Guid UserId { get; init; }
    public Guid MembershipId { get; init; }
    public string ClientId { get; init; } = null!;
    public string ClientName { get; init; } = null!;
    public string AuthorizationId { get; init; } = null!;
    public string[] Scopes { get; init; } = [];
    public string[] Permissions { get; init; } = [];
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public void Revoke(DateTimeOffset at) => RevokedAt ??= at;
}

internal sealed class OAuthConnectionConfiguration : IEntityTypeConfiguration<OAuthConnection>
{
    public void Configure(EntityTypeBuilder<OAuthConnection> builder)
    {
        builder.ToTable("oauth_connections");
        builder.HasIndex(x => new { x.TenantId, x.UserId, x.AuthorizationId }).IsUnique();
    }
}
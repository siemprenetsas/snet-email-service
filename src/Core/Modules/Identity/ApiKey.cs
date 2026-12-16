using Core.Shared;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Core.Modules.Identity;

internal sealed class ApiKey : AuditableEntity, ITenantOwned
{
    private ApiKey() { }

    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = null!;
    public string Prefix { get; private set; } = null!;
    [AuditIgnore]
    public string TokenHash { get; private set; } = null!;
    public string[] Permissions { get; private set; } = [];
    public DateTimeOffset? ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public Guid? RevokedBy { get; private set; }

    public static (ApiKey Key, string Secret) Issue(string name, string[] permissions, DateTimeOffset? expiresAt)
    {
        string secret = "sk_" + SecureTokens.Generate();
        return (new ApiKey
        {
            Name = name.Trim(),
            Prefix = secret[..15],
            TokenHash = SecureTokens.Hash(secret),
            Permissions = permissions.Distinct(StringComparer.Ordinal).ToArray(),
            ExpiresAt = expiresAt?.ToUniversalTime(),
        }, secret);
    }

    public bool Accepts(string secret, DateTimeOffset now) =>
        SecureTokens.Matches(secret, TokenHash) && RevokedAt is null && (ExpiresAt is null || ExpiresAt > now);

    public Result Revoke(Guid actor, DateTimeOffset now)
    {
        if (RevokedAt is not null)
        {
            return Error.Conflict("identity.apikey.revoked", "La clave ya fue revocada.");
        }

        RevokedAt = now;
        RevokedBy = actor;
        return Result.Success();
    }
}

internal sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        builder.ToTable("api_keys");
        builder.Property(k => k.Name).HasMaxLength(100);
        builder.Property(k => k.Prefix).HasMaxLength(15);
        builder.Property(k => k.TokenHash).HasMaxLength(64);
        builder.HasIndex(k => k.Prefix).IsUnique();
        builder.HasIndex(k => new { k.TenantId, k.CreatedAt });
    }
}
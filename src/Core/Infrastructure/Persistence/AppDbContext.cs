using System.Linq.Expressions;

using OpenIddict.EntityFrameworkCore.Models;

using Core.Shared;

using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using Wolverine.EntityFrameworkCore;

namespace Core.Infrastructure.Persistence;

// DbContext único de la aplicación. Cada módulo aporta sus IEntityTypeConfiguration (ver skill `persistence`).
// Toda entidad ITenantOwned queda filtrada por el tenant del contexto (ver skill `multitenancy`).
public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext)
    : DbContext(options), IDataProtectionKeyContext
{
    // Esquema de las tablas de Wolverine (inbox, outbox, nodos). Lo provisiona Wolverine, no las migraciones de EF.
    public const string WolverineSchema = "wolverine";

    // Nombre del filtro global de tenant. Solo las funciones de plataforma de la lista permitida lo omiten
    // con IgnoreQueryFilters([TenantFilter]) (lo vigila un test de arquitectura).
    public const string TenantFilter = "Tenant";

    // Claves de ASP.NET Core Data Protection (cookies, tokens de restablecimiento): compartidas por todas las
    // réplicas y persistentes entre reinicios.
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    // EF Core lo evalúa en cada consulta (parámetro del filtro), no al construir el modelo.
    private Guid? CurrentTenantId => tenantContext.TenantId;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Los enums se guardan como texto: legibles en la BD y estables ante reordenamientos.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(50);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseOpenIddict();
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreApplication>().ToTable("oauth_applications")
            .Property(x => x.ClientId).HasMaxLength(1024);
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreAuthorization>().ToTable("oauth_authorizations");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreScope>().ToTable("oauth_scopes");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreToken>().ToTable("oauth_tokens");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        ApplyEntityConventions(modelBuilder);
        ApplyTenantFilters(modelBuilder);

        // Mapea inbox/outbox de Wolverine para que los mensajes se guarden en la misma transacción que los cambios.
        modelBuilder.MapWolverineEnvelopeStorage(WolverineSchema);
        ExcludeWolverineTablesFromMigrations(modelBuilder);
    }

    // Convenciones de toda entidad que hereda de Entity: concurrencia optimista con la columna de sistema
    // `xmin` de PostgreSQL y eventos de dominio fuera del modelo.
    private static void ApplyEntityConventions(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(Entity).IsAssignableFrom(t.ClrType) && t.BaseType is null))
        {
            var entity = modelBuilder.Entity(entityType.ClrType);
            entity.Ignore(nameof(Entity.DomainEvents));
            entity.Property<uint>("xmin").IsRowVersion();
        }
    }

    // e => e.TenantId == CurrentTenantId. Sin tenant en contexto la comparación con NULL no devuelve filas.
    private void ApplyTenantFilters(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType) && t.BaseType is null))
        {
            ParameterExpression entity = Expression.Parameter(entityType.ClrType, "e");
            BinaryExpression body = Expression.Equal(
                Expression.Convert(Expression.Property(entity, nameof(ITenantOwned.TenantId)), typeof(Guid?)),
                Expression.Property(Expression.Constant(this), nameof(CurrentTenantId)));

            modelBuilder.Entity(entityType.ClrType)
                .HasQueryFilter(TenantFilter, Expression.Lambda(body, entity));
        }
    }

    private static void ExcludeWolverineTablesFromMigrations(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => t.GetSchema() == WolverineSchema))
        {
            entityType.SetIsTableExcludedFromMigrations(true);
        }
    }
}
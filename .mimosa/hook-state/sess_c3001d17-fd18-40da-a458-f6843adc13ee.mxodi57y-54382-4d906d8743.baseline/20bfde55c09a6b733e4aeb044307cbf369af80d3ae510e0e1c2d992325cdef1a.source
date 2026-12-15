using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class OidcResourceConfiguration : IEntityTypeConfiguration<OidcResource>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OidcResource> entity)
    {
        entity.ToTable("resources", "oidc");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Identifier).HasMaxLength(512).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(512);
        entity.Property(x => x.IncludeEmailClaim).HasDefaultValue(false);
        entity.Property(x => x.IncludeGroupsClaim).HasDefaultValue(false);
        entity.HasIndex(x => x.Identifier).IsUnique();
        entity.HasIndex(x => x.Enabled);

        entity.HasMany(x => x.Scopes)
            .WithOne(x => x.Resource)
            .HasForeignKey(x => x.ResourceId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class OidcScopeConfiguration : IEntityTypeConfiguration<OidcScope>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OidcScope> entity)
    {
        entity.ToTable("scopes", "oidc");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(128).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(512);
        entity.HasIndex(x => x.Name).IsUnique();
        entity.HasIndex(x => x.ResourceId);
        entity.Property<uint>("xmin").IsRowVersion();
    }
}

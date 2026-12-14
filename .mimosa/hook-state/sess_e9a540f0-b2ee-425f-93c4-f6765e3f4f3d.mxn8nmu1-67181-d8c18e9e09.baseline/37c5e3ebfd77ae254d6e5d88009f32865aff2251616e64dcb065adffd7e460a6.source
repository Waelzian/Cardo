using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayPluginMetadataConfiguration : IEntityTypeConfiguration<GatewayPluginMetadata>
{
    public void Configure(EntityTypeBuilder<GatewayPluginMetadata> entity)
    {
        entity.ToTable("plugin_metadata", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.PluginName).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Body).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Hash).HasMaxLength(64).IsRequired();

        entity.HasIndex(x => new { x.DeploymentId, x.PluginName }).IsUnique();

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

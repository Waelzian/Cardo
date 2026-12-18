using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayEnvironmentGrantConfiguration : IEntityTypeConfiguration<GatewayEnvironmentGrant>
{
    public void Configure(EntityTypeBuilder<GatewayEnvironmentGrant> entity)
    {
        entity.ToTable("environment_grants", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.AllowedHostnames).HasColumnType("text[]").IsRequired();
        entity.Property(x => x.AllowedPathPrefixes).HasColumnType("text[]").IsRequired();

        entity.HasIndex(x => new { x.DeploymentId, x.EnvironmentId }).IsUnique();
        entity.HasIndex(x => x.EnvironmentId);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Environment)
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

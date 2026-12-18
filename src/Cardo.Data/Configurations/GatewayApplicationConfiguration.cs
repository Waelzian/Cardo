using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayApplicationConfiguration : IEntityTypeConfiguration<GatewayApplication>
{
    public void Configure(EntityTypeBuilder<GatewayApplication> entity)
    {
        entity.ToTable("applications", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.Property(x => x.ResourceIdentifier).HasMaxLength(512);

        entity.HasIndex(x => new { x.EnvironmentId, x.DeploymentId, x.Name }).IsUnique();
        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => x.DeploymentId);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Routes)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayStreamProfileConfiguration : IEntityTypeConfiguration<GatewayStreamProfile>
{
    public void Configure(EntityTypeBuilder<GatewayStreamProfile> entity)
    {
        entity.ToTable("stream_profiles", "gateway", table =>
            table.HasCheckConstraint(
                "ck_gateway_stream_profiles_status",
                "status IN ('draft', 'applying', 'applied', 'drift', 'failed', 'inconsistent')"));

        entity.HasKey(x => x.DeploymentId);
        entity.Property(x => x.Listeners).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.AppliedHash).HasMaxLength(64);
        entity.Property(x => x.LastError).HasMaxLength(2000);

        entity.HasOne(x => x.Deployment)
            .WithOne()
            .HasForeignKey<GatewayStreamProfile>(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

using Mc609.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mc609.Data.Configurations;

public sealed class GatewayPublishRecordConfiguration : IEntityTypeConfiguration<GatewayPublishRecord>
{
    public void Configure(EntityTypeBuilder<GatewayPublishRecord> entity)
    {
        entity.ToTable("publishes", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Status).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Source).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Note).HasMaxLength(256);
        entity.Property(x => x.BaselineJson).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.DiffJson).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.ValidationJson).HasColumnType("jsonb");
        entity.HasIndex(x => x.CreatedAt);
        entity.HasIndex(x => x.Status);
        entity.HasIndex(x => x.Version);

        entity.HasOne<GatewayConfigSnapshot>()
            .WithMany()
            .HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

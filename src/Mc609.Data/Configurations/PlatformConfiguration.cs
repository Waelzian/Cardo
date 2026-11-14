using Mc609.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mc609.Data.Configurations;

public sealed class PlatformSettingConfiguration : IEntityTypeConfiguration<PlatformSetting>
{
    public void Configure(EntityTypeBuilder<PlatformSetting> entity)
    {
        entity.ToTable("platform_settings", "platform");
        entity.HasKey(x => x.Key);
        entity.Property(x => x.Key).HasMaxLength(128);
        entity.Property(x => x.Value).IsRequired();
        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> entity)
    {
        entity.ToTable("audit_logs", "platform");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).UseIdentityAlwaysColumn();
        entity.Property(x => x.Action).HasMaxLength(64).IsRequired();
        entity.Property(x => x.ActorName).HasMaxLength(128);
        entity.Property(x => x.TargetType).HasMaxLength(64);
        entity.Property(x => x.TargetId).HasMaxLength(128);
        entity.Property(x => x.Detail).HasColumnType("jsonb");
        entity.Property(x => x.IpAddress).HasMaxLength(64);
        entity.HasIndex(x => x.OccurredAt);
        entity.HasIndex(x => new { x.Action, x.OccurredAt });
    }
}

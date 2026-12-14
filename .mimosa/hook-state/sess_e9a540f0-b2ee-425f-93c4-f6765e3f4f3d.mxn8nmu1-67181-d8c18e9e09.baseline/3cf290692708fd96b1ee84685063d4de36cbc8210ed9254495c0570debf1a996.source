using Cardo.Data.Entities;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class IdpSettingConfiguration : IEntityTypeConfiguration<IdpSetting>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<IdpSetting> entity)
    {
        entity.ToTable("settings", "idp");
        entity.HasKey(x => x.Key);
        entity.Property(x => x.Key).HasMaxLength(128);
        entity.Property(x => x.Value).IsRequired();
        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class IdpAuditEventConfiguration : IEntityTypeConfiguration<IdpAuditEvent>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<IdpAuditEvent> entity)
    {
        entity.ToTable("audit_events", "idp");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).UseIdentityAlwaysColumn();
        entity.Property(x => x.Action).HasMaxLength(CardoLimits.AuditActionMaxLength).IsRequired();
        entity.Property(x => x.ActorName).HasMaxLength(CardoLimits.AuditActorNameMaxLength);
        entity.Property(x => x.ActorType).HasMaxLength(32).IsRequired();
        entity.Property(x => x.Result).HasMaxLength(32).IsRequired();
        entity.Property(x => x.TargetType).HasMaxLength(CardoLimits.AuditTargetTypeMaxLength);
        entity.Property(x => x.TargetId).HasMaxLength(CardoLimits.AuditTargetIdMaxLength);
        entity.Property(x => x.Detail).HasColumnType("jsonb");
        entity.Property(x => x.IpAddress).HasMaxLength(CardoLimits.AuditIpMaxLength);
        entity.Property(x => x.UserAgent).HasMaxLength(512);
        entity.Property(x => x.RequestId).HasMaxLength(128);
        entity.Property(x => x.BeforeHash).HasMaxLength(64);
        entity.Property(x => x.AfterHash).HasMaxLength(64);
        entity.HasIndex(x => x.OccurredAt);
        entity.HasIndex(x => new { x.Action, x.OccurredAt });
        entity.HasIndex(x => x.ActorId);
    }
}

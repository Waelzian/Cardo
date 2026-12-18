using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class AlertNotificationChannelConfiguration : IEntityTypeConfiguration<AlertNotificationChannel>
{
    public void Configure(EntityTypeBuilder<AlertNotificationChannel> entity)
    {
        entity.ToTable("alert_notification_channels", "platform");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
        entity.Property(x => x.MinSeverity).HasMaxLength(16).IsRequired();
        entity.Property(x => x.EncryptedUrl).HasMaxLength(4096).IsRequired();
        entity.Property(x => x.UrlHint).HasMaxLength(256).IsRequired();
        entity.Property(x => x.EncryptedSecret).HasMaxLength(2048);
        entity.Property(x => x.LastTestError).HasMaxLength(512);
        entity.HasIndex(x => new { x.EnvironmentId, x.Name }).IsUnique();
        entity.HasIndex(x => x.EnvironmentId);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

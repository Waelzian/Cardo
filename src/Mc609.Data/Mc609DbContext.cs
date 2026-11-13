using Mc609.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Data;

public sealed class Mc609DbContext(DbContextOptions<Mc609DbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Credential> Credentials => Set<Credential>();

    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users", "identity");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UserName).HasMaxLength(64).IsRequired();
            entity.Property(x => x.NormalizedUserName).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(256);
            entity.Property(x => x.NormalizedEmail).HasMaxLength(256);
            entity.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
            entity.HasIndex(x => x.NormalizedUserName).IsUnique();
            entity.HasIndex(x => x.NormalizedEmail).IsUnique().HasFilter("normalized_email IS NOT NULL");
            entity.HasOne(x => x.PasswordCredential)
                .WithOne(x => x.User)
                .HasForeignKey<Credential>(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Property<uint>("xmin").IsRowVersion();
        });

        modelBuilder.Entity<Credential>(entity =>
        {
            entity.ToTable("credentials", "identity");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Secret).IsRequired();
            entity.HasIndex(x => new { x.UserId, x.Type }).IsUnique();
            entity.Property<uint>("xmin").IsRowVersion();
        });

        modelBuilder.Entity<PlatformSetting>(entity =>
        {
            entity.ToTable("platform_settings", "platform");
            entity.HasKey(x => x.Key);
            entity.Property(x => x.Key).HasMaxLength(128);
            entity.Property(x => x.Value).IsRequired();
            entity.Property<uint>("xmin").IsRowVersion();
        });

        modelBuilder.Entity<AuditLog>(entity =>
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
        });
    }
}

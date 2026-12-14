using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class AppPackageConfiguration : IEntityTypeConfiguration<AppPackage>
{
    public void Configure(EntityTypeBuilder<AppPackage> entity)
    {
        entity.ToTable("packages", "app", table =>
            table.HasCheckConstraint(
                "ck_app_packages_source",
                "source IN ('builtin', 'uploaded', 'freeform')"));

        entity.HasKey(x => x.Id).HasName("pk_app_packages");
        entity.Property(x => x.Slug).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(2000);
        entity.Property(x => x.IconUrl).HasMaxLength(1000);
        entity.Property(x => x.Source).HasMaxLength(20).IsRequired();

        entity.HasIndex(x => x.Slug)
            .IsUnique()
            .HasDatabaseName("ix_app_packages_slug")
            .HasFilter("deleted_at IS NULL");
        entity.HasIndex(x => x.CurrentVersionId)
            .HasDatabaseName("ix_app_packages_current_version_id");

        entity.HasOne(x => x.CurrentVersion)
            .WithMany()
            .HasForeignKey(x => x.CurrentVersionId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class AppPackageVersionConfiguration : IEntityTypeConfiguration<AppPackageVersion>
{
    public void Configure(EntityTypeBuilder<AppPackageVersion> entity)
    {
        entity.ToTable("package_versions", "app");
        entity.HasKey(x => x.Id).HasName("pk_app_package_versions");
        entity.Property(x => x.Version).HasMaxLength(50).IsRequired();
        // 规范化 JSON 必须按原字符串保存，jsonb 会重排键并破坏签名。
        entity.Property(x => x.ManifestJson).IsRequired();
        entity.Property(x => x.ManifestSha256).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Signature).HasMaxLength(512).IsRequired();
        entity.Property(x => x.ReleaseNotes).HasMaxLength(4000);
        entity.Property(x => x.PublishedByName).HasMaxLength(200);

        entity.HasIndex(x => new { x.PackageId, x.Version })
            .IsUnique()
            .HasDatabaseName("ix_app_package_versions_package_version");
        entity.HasIndex(x => x.PublishedAt)
            .HasDatabaseName("ix_app_package_versions_published_at");

        entity.HasOne(x => x.Package)
            .WithMany()
            .HasForeignKey(x => x.PackageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

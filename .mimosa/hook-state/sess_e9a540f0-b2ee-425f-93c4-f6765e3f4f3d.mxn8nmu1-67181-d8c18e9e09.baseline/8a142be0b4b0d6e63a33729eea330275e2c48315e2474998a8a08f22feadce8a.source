using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class PanelSessionConfiguration : IEntityTypeConfiguration<PanelSession>
{
    public void Configure(EntityTypeBuilder<PanelSession> entity)
    {
        entity.ToTable("panel_sessions", "control");
        entity.HasKey(x => x.Sid);
        entity.Property(x => x.Sid).HasMaxLength(64);
        entity.Property(x => x.UserName).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Email).HasMaxLength(256);
        entity.Property(x => x.AccessTokenProtected).IsRequired();
        entity.Property(x => x.Scope).HasMaxLength(2048).IsRequired();
        entity.Property(x => x.Amr).HasMaxLength(256);
        entity.HasIndex(x => x.UserId);
        entity.HasIndex(x => x.ExpiresAt);
        entity.HasIndex(x => x.RevokedAt);
    }
}

public sealed class BreakGlassCredentialConfiguration : IEntityTypeConfiguration<BreakGlassCredential>
{
    public void Configure(EntityTypeBuilder<BreakGlassCredential> entity)
    {
        entity.ToTable(
            "break_glass_credentials",
            "control",
            table => table.HasCheckConstraint("ck_break_glass_singleton", "id = 1"));
        entity.HasKey(x => x.Id);
        entity.Property(x => x.PasswordHash).IsRequired();
    }
}

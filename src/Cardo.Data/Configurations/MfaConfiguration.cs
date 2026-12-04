using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class MfaRecoveryCodeConfiguration : IEntityTypeConfiguration<MfaRecoveryCode>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<MfaRecoveryCode> entity)
    {
        entity.ToTable("mfa_recovery_codes", "identity");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.CodeHash).IsRequired();
        entity.HasIndex(x => x.UserId);
        entity.HasIndex(x => x.UsedAt);
        entity.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class LoginChallengeConfiguration : IEntityTypeConfiguration<LoginChallenge>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<LoginChallenge> entity)
    {
        entity.ToTable("login_challenges", "identity");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Purpose).HasMaxLength(32).IsRequired();
        entity.Property(x => x.AuthMethod).HasMaxLength(32).IsRequired();
        entity.Property(x => x.Amr).HasColumnType("text[]").IsRequired();
        entity.Property(x => x.Ip).HasMaxLength(64);
        entity.Property(x => x.CookieHash).HasMaxLength(64).IsRequired();
        entity.HasIndex(x => x.ExpiresAt);
        entity.HasIndex(x => x.UserId);
    }
}

using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class CredentialConfiguration : IEntityTypeConfiguration<Credential>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<Credential> entity)
    {
        entity.ToTable("credentials", "identity");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Type).HasMaxLength(32).IsRequired();
        entity.Property(x => x.Secret).IsRequired();
        entity.HasIndex(x => new { x.UserId, x.Type }).IsUnique();
        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class PasskeyConfiguration : IEntityTypeConfiguration<Passkey>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<Passkey> entity)
    {
        entity.ToTable("passkeys", "identity");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.CredentialId).IsRequired();
        entity.Property(x => x.PublicKey).IsRequired();
        entity.Property(x => x.Name).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Transports).HasMaxLength(128);
        entity.HasIndex(x => x.CredentialId).IsUnique();
        entity.HasIndex(x => x.UserId);
        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class OneTimeTokenConfiguration : IEntityTypeConfiguration<OneTimeToken>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OneTimeToken> entity)
    {
        entity.ToTable("one_time_tokens", "identity");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
        entity.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Email).HasMaxLength(256);
        entity.HasIndex(x => x.TokenHash).IsUnique();
        entity.HasIndex(x => new { x.UserId, x.Kind });
        entity.HasIndex(x => x.ExpiresAt);

        entity.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

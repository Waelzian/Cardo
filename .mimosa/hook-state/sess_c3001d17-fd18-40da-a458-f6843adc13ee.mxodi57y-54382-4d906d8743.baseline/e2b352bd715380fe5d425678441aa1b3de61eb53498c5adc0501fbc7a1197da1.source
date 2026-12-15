using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class UserGroupConfiguration : IEntityTypeConfiguration<UserGroup>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<UserGroup> entity)
    {
        entity.ToTable("user_groups", "identity");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(64).IsRequired();
        entity.Property(x => x.NormalizedName).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(256);
        entity.HasIndex(x => x.NormalizedName).IsUnique();
        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GroupMemberConfiguration : IEntityTypeConfiguration<GroupMember>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<GroupMember> entity)
    {
        entity.ToTable("group_members", "identity");
        entity.HasKey(x => new { x.GroupId, x.UserId });
        entity.HasIndex(x => x.UserId);

        entity.HasOne(x => x.Group)
            .WithMany(x => x.Members)
            .HasForeignKey(x => x.GroupId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.User)
            .WithMany(x => x.GroupMembers)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

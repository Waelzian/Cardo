using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class NodeEnvironmentGrantConfiguration : IEntityTypeConfiguration<NodeEnvironmentGrant>
{
    public void Configure(EntityTypeBuilder<NodeEnvironmentGrant> entity)
    {
        entity.ToTable("environment_grants", "server");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.AllowedBindPaths).HasColumnType("text[]").IsRequired();

        entity.HasIndex(x => new { x.NodeId, x.EnvironmentId }).IsUnique();
        entity.HasIndex(x => x.EnvironmentId);

        entity.HasOne(x => x.Node)
            .WithMany()
            .HasForeignKey(x => x.NodeId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Environment)
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

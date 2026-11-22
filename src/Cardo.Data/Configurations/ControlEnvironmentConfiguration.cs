using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class ControlEnvironmentConfiguration : IEntityTypeConfiguration<ControlEnvironment>
{
    public void Configure(EntityTypeBuilder<ControlEnvironment> entity)
    {
        entity.ToTable("environments", "control");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.HasIndex(x => x.Name).IsUnique().HasFilter("deleted_at IS NULL");
        entity.HasIndex(x => x.SortOrder);
        entity.Property<uint>("xmin").IsRowVersion();
    }
}

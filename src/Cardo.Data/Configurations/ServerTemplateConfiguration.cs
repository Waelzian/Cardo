using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class ServerCommandTemplateConfiguration
    : IEntityTypeConfiguration<ServerCommandTemplate>
{
    public void Configure(EntityTypeBuilder<ServerCommandTemplate> entity)
    {
        entity.ToTable("server_command_templates", "server");
        entity.HasKey(x => x.Id).HasName("pk_server_command_templates");
        entity.Property(x => x.Name).HasMaxLength(80).IsRequired();
        entity.Property(x => x.Category).HasMaxLength(40).IsRequired();
        entity.Property(x => x.Action).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DefaultTarget).HasMaxLength(255);
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.Property(x => x.CreatedByName).HasMaxLength(128);

        entity.HasIndex(x => x.Name)
            .HasDatabaseName("ix_server_command_templates_name")
            .IsUnique();
        entity.HasIndex(x => x.Category)
            .HasDatabaseName("ix_server_command_templates_category");
    }
}

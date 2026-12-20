using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ResolveDesk.Domain.Entities;

namespace ResolveDesk.Infrastructure.Persistence.Configurations;

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Name).IsRequired().HasMaxLength(100);
        builder.Property(c => c.NormalizedName)
            .IsRequired()
            .HasMaxLength(100)
            .HasComputedColumnSql("lower(btrim(\"Name\"))", stored: true);
        builder.HasIndex(c => c.NormalizedName).IsUnique();
        builder.Property(c => c.Description).HasMaxLength(300);
        builder.Property(c => c.IsActive).IsRequired();

        builder.HasData(
            new Category { Id = 1, Name = "Soporte Técnico", Description = "Fallas de hardware, software y red.", IsActive = true },
            new Category { Id = 2, Name = "Accesos y Cuentas", Description = "Altas, bajas y restablecimiento de contraseñas.", IsActive = true },
            new Category { Id = 3, Name = "Facturación y Licencias", Description = "Consultas de pagos, licencias y suscripciones.", IsActive = true },
            new Category { Id = 4, Name = "General", Description = "Solicitudes operativas generales.", IsActive = true }
        );
    }
}

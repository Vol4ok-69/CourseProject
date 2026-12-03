using Domain.Entities;
using Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Data.Configurations;

public class SeverityLookupConfiguration : IEntityTypeConfiguration<SeverityLookup>
{
    public void Configure(EntityTypeBuilder<SeverityLookup> builder)
    {
        builder.ToTable("Severities");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(128);
        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasData(
            new SeverityLookup { Id = Severity.Info, Code = "Info", Name = "Информация" },
            new SeverityLookup { Id = Severity.Warning, Code = "Warning", Name = "Предупреждение" },
            new SeverityLookup { Id = Severity.Error, Code = "Error", Name = "Ошибка" },
            new SeverityLookup { Id = Severity.Critical, Code = "Critical", Name = "Критическая" });
    }
}

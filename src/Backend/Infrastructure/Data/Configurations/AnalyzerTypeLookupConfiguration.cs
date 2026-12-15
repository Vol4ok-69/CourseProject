using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

/// <summary>
/// Конфигурация EF Core для FK-справочника целостности схемы PostgreSQL <c>AnalyzerTypes</c>.
/// Таблица контролирует допустимые значения <see cref="AnalyzerType"/> на уровне БД и ERD и намеренно не джойнится в горячих read-запросах.
/// </summary>
public class AnalyzerTypeLookupConfiguration : IEntityTypeConfiguration<AnalyzerTypeLookup>
{
    public void Configure(EntityTypeBuilder<AnalyzerTypeLookup> builder)
    {
        builder.ToTable("AnalyzerTypes");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(128);
        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasData(
            new AnalyzerTypeLookup { Id = AnalyzerType.CSharp, Code = "CSharp", Name = "C# Анализатор" },
            new AnalyzerTypeLookup { Id = AnalyzerType.Database, Code = "Database", Name = "Анализатор БД" },
            new AnalyzerTypeLookup { Id = AnalyzerType.Sql, Code = "Sql", Name = "SQL Анализатор" },
            new AnalyzerTypeLookup { Id = AnalyzerType.Security, Code = "Security", Name = "Анализатор безопасности" });
    }
}

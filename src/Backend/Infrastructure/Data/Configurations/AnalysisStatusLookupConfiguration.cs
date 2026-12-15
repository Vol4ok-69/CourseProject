using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

/// <summary>
/// Конфигурация EF Core для FK-справочника целостности схемы PostgreSQL <c>AnalysisStatuses</c>.
/// Таблица контролирует допустимые значения <see cref="AnalysisStatus"/> на уровне БД и ERD и намеренно не джойнится в горячих read-запросах.
/// </summary>
public class AnalysisStatusLookupConfiguration : IEntityTypeConfiguration<AnalysisStatusLookup>
{
    public void Configure(EntityTypeBuilder<AnalysisStatusLookup> builder)
    {
        builder.ToTable("AnalysisStatuses");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(128);
        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasData(
            new AnalysisStatusLookup { Id = AnalysisStatus.Pending, Code = "Pending", Name = "Ожидает выполнения" },
            new AnalysisStatusLookup { Id = AnalysisStatus.Running, Code = "Running", Name = "Выполняется" },
            new AnalysisStatusLookup { Id = AnalysisStatus.Completed, Code = "Completed", Name = "Завершён" },
            new AnalysisStatusLookup { Id = AnalysisStatus.Failed, Code = "Failed", Name = "Ошибка" });
    }
}

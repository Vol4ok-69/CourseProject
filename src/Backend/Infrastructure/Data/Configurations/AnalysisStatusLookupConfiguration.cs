using Domain.Entities;
using Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Data.Configurations;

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

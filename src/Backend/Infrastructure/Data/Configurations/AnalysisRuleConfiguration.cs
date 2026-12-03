using Domain.Entities;
using Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Data.Configurations;

public class AnalysisRuleConfiguration : IEntityTypeConfiguration<AnalysisRule>
{
    public void Configure(EntityTypeBuilder<AnalysisRule> builder)
    {
        builder.ToTable("AnalysisRules");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityByDefaultColumn();
        builder.Property(x => x.Code).IsRequired().HasMaxLength(128);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(256);
        builder.Property(x => x.Description).IsRequired(false);
        builder.Property(x => x.AnalyzerType).IsRequired();
        builder.Property(x => x.DefaultSeverity).IsRequired();
        builder.Property(x => x.IsActive).IsRequired().HasDefaultValue(true);

        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasOne<AnalyzerTypeLookup>()
            .WithMany()
            .HasForeignKey("AnalyzerType")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SeverityLookup>()
            .WithMany()
            .HasForeignKey("DefaultSeverity")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasData(
            new AnalysisRule { Id = 1, Code = "CSHARP001", Name = "Large Class", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 2, Code = "CSHARP002", Name = "Long Method", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 3, Code = "SQL001", Name = "Unsafe SQL Query", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 4, Code = "SQL002", Name = "SELECT * Usage", AnalyzerType = AnalyzerType.Sql, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 5, Code = "SEC001", Name = "Hardcoded Secrets", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 6, Code = "SEC002", Name = "Plaintext Config Secrets", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 7, Code = "SEC003", Name = "Insecure CORS", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 8, Code = "SEC004", Name = "Weak Cryptography", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 9, Code = "SEC005", Name = "Disabled Certificate Validation", AnalyzerType = AnalyzerType.Security, DefaultSeverity = Severity.Critical, IsActive = true },
            new AnalysisRule { Id = 10, Code = "DB01", Name = "Database Rule 01", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 11, Code = "DB02", Name = "Database Rule 02", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 12, Code = "DB03", Name = "Database Rule 03", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 13, Code = "DB04", Name = "Database Rule 04", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 14, Code = "DB05", Name = "Database Rule 05", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 15, Code = "DB_CONTAINER_UNAVAILABLE", Name = "Database Container Unavailable", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 16, Code = "MISSING_DBCONTEXT", Name = "Missing DbContext", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Info, IsActive = true },
            new AnalysisRule { Id = 17, Code = "DB_ROSLYN_WARNING", Name = "Roslyn Warning", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 18, Code = "DB_EXTRACTION_ERROR", Name = "Model Extraction Error", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 19, Code = "CONTAINER_ERROR", Name = "Database Container Error", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 20, Code = "CONTAINER_TIMEOUT", Name = "Database Container Timeout", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 21, Code = "INTERNAL_ANALYZER_ERROR", Name = "Internal Database Analyzer Error", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 22, Code = "UNSUPPORTED_FLUENT_API", Name = "Unsupported Fluent API", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true },
            new AnalysisRule { Id = 23, Code = "SYNTAX_ERROR", Name = "Database Model Syntax Error", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Error, IsActive = true },
            new AnalysisRule { Id = 24, Code = "AMBIGUOUS_MODEL", Name = "Ambiguous Database Model", AnalyzerType = AnalyzerType.Database, DefaultSeverity = Severity.Warning, IsActive = true });
    }
}

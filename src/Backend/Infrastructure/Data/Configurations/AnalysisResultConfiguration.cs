using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class AnalysisResultConfiguration : IEntityTypeConfiguration<AnalysisResult>
{
    public void Configure(EntityTypeBuilder<AnalysisResult> builder)
    {
        builder.HasKey(result => result.Id);

        builder.Property(result => result.Id)
            .UseIdentityByDefaultColumn();

        builder.Property(result => result.FilePath)
            .IsRequired();

        builder.Property(result => result.LineNumber)
            .IsRequired();

        builder.Property(result => result.ColumnNumber)
            .IsRequired(false);

        builder.Property(result => result.DiagnosticCode)
            .IsRequired(false)
            .HasMaxLength(64);

        builder.Ignore(result => result.Rule);

        builder.Property(result => result.Message)
            .IsRequired();

        builder.Property(result => result.Severity)
            .HasColumnName("SeverityId")
            .IsRequired();

        builder.Property(result => result.Recommendation)
            .IsRequired(false);

        builder.HasOne(result => result.Analysis)
            .WithMany(analysis => analysis.Results)
            .HasForeignKey(result => result.AnalysisId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(result => result.AnalysisRule)
            .WithMany(rule => rule.Results)
            .HasForeignKey(result => result.RuleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SeverityLookup>()
            .WithMany()
            .HasForeignKey("Severity")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(result => result.Severity)
            .HasDatabaseName("IX_AnalysisResults_SeverityId");
    }
}

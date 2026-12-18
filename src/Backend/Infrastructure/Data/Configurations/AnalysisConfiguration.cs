using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class AnalysisConfiguration : IEntityTypeConfiguration<Analysis>
{
    public void Configure(EntityTypeBuilder<Analysis> builder)
    {
        builder.HasKey(analysis => analysis.Id);

        builder.Property(analysis => analysis.Id)
            .UseIdentityByDefaultColumn();

        builder.Property(analysis => analysis.Status)
            .HasColumnName("AnalysisStatusId")
            .IsRequired();

        builder.Property(analysis => analysis.CreatedAt)
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(analysis => analysis.StartedAt)
            .IsRequired(false);

        builder.Property(analysis => analysis.CompletedAt)
            .IsRequired(false);

        builder.Property(analysis => analysis.LeaseExpiration)
            .IsRequired(false);

        builder.Property(analysis => analysis.ExecutionToken)
            .IsRequired(false);

        builder.Property(analysis => analysis.ErrorMessage)
            .IsRequired(false);

        builder.Property(analysis => analysis.AttemptCount)
            .IsRequired()
            .HasDefaultValue(0);

        builder.Property(analysis => analysis.MaxAttempts)
            .IsRequired()
            .HasDefaultValue(3);

        builder.Property(analysis => analysis.NextAttemptAt)
            .IsRequired(false);

        builder.ToTable("Analyses", table =>
        {
            table.HasCheckConstraint("CK_Analyses_AttemptCount", "\"AttemptCount\" >= 0");
            table.HasCheckConstraint("CK_Analyses_MaxAttempts", "\"MaxAttempts\" > 0");
        });

        builder.HasOne(analysis => analysis.Commit)
            .WithMany(commit => commit.Analyses)
            .HasForeignKey(analysis => analysis.CommitId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<AnalysisStatusLookup>()
            .WithMany()
            .HasForeignKey("Status")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(analysis => analysis.Results)
            .WithOne(result => result.Analysis)
            .HasForeignKey(result => result.AnalysisId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(analysis => new { analysis.CommitId, analysis.CreatedAt })
            .HasDatabaseName("IX_Analyses_CommitId_CreatedAt");

        builder.HasIndex(analysis => new { analysis.Status, analysis.CreatedAt })
            .HasDatabaseName("IX_Analyses_AnalysisStatusId_CreatedAt");

        builder.HasIndex(analysis => new { analysis.Status, analysis.NextAttemptAt, analysis.CreatedAt })
            .HasDatabaseName("IX_Analyses_AnalysisStatusId_NextAttemptAt_CreatedAt");
    }
}

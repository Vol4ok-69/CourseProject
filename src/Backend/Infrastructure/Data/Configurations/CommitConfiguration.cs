using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class CommitConfiguration : IEntityTypeConfiguration<Commit>
{
    public void Configure(EntityTypeBuilder<Commit> builder)
    {
        builder.HasKey(commit => commit.Id);

        builder.Property(commit => commit.Id)
            .UseIdentityByDefaultColumn();

        builder.Property(commit => commit.CommitHash)
            .IsRequired();

        builder.Property(commit => commit.CommitDate)
            .IsRequired();

        builder.Property(commit => commit.ParentHashes)
            .IsRequired()
            .HasDefaultValue(Array.Empty<string>());

        builder.Property(commit => commit.IsVerified)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(commit => commit.Message)
            .IsRequired(false);

        builder.Property(commit => commit.GitHubUrl)
            .IsRequired();

        builder.HasOne(commit => commit.Project)
            .WithMany(project => project.Commits)
            .HasForeignKey(commit => commit.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(commit => commit.ProjectId);

        builder.HasIndex(commit => new { commit.ProjectId, commit.CommitHash })
            .IsUnique();

        builder.HasMany(commit => commit.Analyses)
            .WithOne(analysis => analysis.Commit)
            .HasForeignKey(analysis => analysis.CommitId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

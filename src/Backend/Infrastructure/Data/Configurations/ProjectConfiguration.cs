using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.HasKey(project => project.Id);

        builder.Property(project => project.Id)
            .UseIdentityByDefaultColumn();

        builder.Property(project => project.Name)
            .IsRequired();

        builder.Property(project => project.RepoUrl)
            .IsRequired();

        builder.Property(project => project.LastSyncedCommitHash)
            .HasMaxLength(64);

        builder.Property(project => project.LastSyncedBranch)
            .HasMaxLength(255);

        builder.Property(project => project.LastSyncedRepositoryId)
            .HasMaxLength(255);

        builder.Property(project => project.LastSyncedRepositoryHost)
            .HasMaxLength(255);

        builder.Property(project => project.LastSyncedAt);

        builder.HasOne(project => project.Owner)
            .WithMany(user => user.Projects)
            .HasForeignKey(project => project.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(project => project.OwnerId);

        builder.HasIndex(project => new { project.OwnerId, project.Name })
            .IsUnique();

        builder.HasMany(project => project.Commits)
            .WithOne(commit => commit.Project)
            .HasForeignKey(commit => commit.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

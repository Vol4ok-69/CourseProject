using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class ProjectRuleSettingConfiguration : IEntityTypeConfiguration<ProjectRuleSetting>
{
    public void Configure(EntityTypeBuilder<ProjectRuleSetting> builder)
    {
        builder.ToTable("ProjectRuleSettings");

        builder.HasKey(x => new { x.ProjectId, x.RuleId });

        builder.Property(x => x.IsEnabled)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(x => x.SeverityOverride)
            .HasColumnName("SeverityOverrideId")
            .IsRequired(false);

        builder.Property(x => x.Configuration)
            .HasColumnType("jsonb")
            .IsRequired(false);

        builder.HasOne(x => x.Project)
            .WithMany(p => p.RuleSettings)
            .HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Rule)
            .WithMany(r => r.ProjectSettings)
            .HasForeignKey(x => x.RuleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<SeverityLookup>()
            .WithMany()
            .HasForeignKey("SeverityOverride")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.SeverityOverride)
            .HasDatabaseName("IX_ProjectRuleSettings_SeverityOverrideId");
    }
}

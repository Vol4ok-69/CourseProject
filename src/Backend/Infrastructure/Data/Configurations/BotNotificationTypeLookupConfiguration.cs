using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

/// <summary>
/// Конфигурация EF Core для справочника <c>BotNotificationTypes</c>.
/// </summary>
public class BotNotificationTypeLookupConfiguration : IEntityTypeConfiguration<BotNotificationTypeLookup>
{
    public void Configure(EntityTypeBuilder<BotNotificationTypeLookup> builder)
    {
        builder.ToTable("BotNotificationTypes");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(128);
        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasData(
            new BotNotificationTypeLookup { Id = BotNotificationType.AnalysisCompleted, Code = "AnalysisCompleted", Name = "Анализ завершён" },
            new BotNotificationTypeLookup { Id = BotNotificationType.AnalysisFailed, Code = "AnalysisFailed", Name = "Анализ завершился ошибкой" });
    }
}

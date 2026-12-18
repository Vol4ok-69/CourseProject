using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

/// <summary>
/// Конфигурация EF Core для справочника <c>BotNotificationStatuses</c>.
/// </summary>
public class BotNotificationStatusLookupConfiguration : IEntityTypeConfiguration<BotNotificationStatusLookup>
{
    public void Configure(EntityTypeBuilder<BotNotificationStatusLookup> builder)
    {
        builder.ToTable("BotNotificationStatuses");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Code).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(128);
        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasData(
            new BotNotificationStatusLookup { Id = BotNotificationStatus.Pending, Code = "Pending", Name = "Ожидает отправки" },
            new BotNotificationStatusLookup { Id = BotNotificationStatus.Processing, Code = "Processing", Name = "В обработке" },
            new BotNotificationStatusLookup { Id = BotNotificationStatus.Sent, Code = "Sent", Name = "Отправлено" },
            new BotNotificationStatusLookup { Id = BotNotificationStatus.Failed, Code = "Failed", Name = "Ошибка доставки" },
            new BotNotificationStatusLookup { Id = BotNotificationStatus.Cancelled, Code = "Cancelled", Name = "Отменено" });
    }
}

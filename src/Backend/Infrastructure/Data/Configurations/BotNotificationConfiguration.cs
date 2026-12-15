using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class BotNotificationConfiguration : IEntityTypeConfiguration<BotNotification>
{
    public void Configure(EntityTypeBuilder<BotNotification> builder)
    {
        builder.ToTable("BotNotificationOutbox", table =>
        {
            table.HasCheckConstraint("CK_BotNotificationOutbox_Attempts", "\"Attempts\" >= 0");
        });

        builder.HasKey(notification => notification.Id);

        builder.Property(notification => notification.Id)
            .UseIdentityByDefaultColumn();

        builder.Property(notification => notification.UserId)
            .IsRequired();

        builder.Property(notification => notification.BotAccountId)
            .IsRequired(false);

        builder.Property(notification => notification.NotificationType)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(50);

        builder.Property(notification => notification.Payload)
            .IsRequired()
            .HasColumnType("jsonb");

        builder.Property(notification => notification.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(notification => notification.Attempts)
            .IsRequired()
            .HasDefaultValue(0);

        builder.Property(notification => notification.CreatedAt)
            .IsRequired();

        builder.Property(notification => notification.NextAttemptAt)
            .IsRequired();

        builder.Property(notification => notification.LockedUntil)
            .IsRequired(false);

        builder.Property(notification => notification.ClaimToken)
            .IsRequired(false);

        builder.Property(notification => notification.SentAt)
            .IsRequired(false);

        builder.Property(notification => notification.LastError)
            .IsRequired(false);

        builder.HasOne(notification => notification.User)
            .WithMany(user => user.BotNotifications)
            .HasForeignKey(notification => notification.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(notification => notification.BotAccount)
            .WithMany(account => account.Notifications)
            .HasForeignKey(notification => notification.BotAccountId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(notification => new { notification.Status, notification.NextAttemptAt })
            .HasDatabaseName("IX_BotNotificationOutbox_Status_NextAttemptAt");

        builder.HasIndex(notification => notification.UserId)
            .HasDatabaseName("IX_BotNotificationOutbox_UserId");

        builder.HasIndex(notification => notification.BotAccountId)
            .HasDatabaseName("IX_BotNotificationOutbox_BotAccountId");
    }
}

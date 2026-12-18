using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class BotNotificationConfiguration : IEntityTypeConfiguration<BotNotification>
{
    public void Configure(EntityTypeBuilder<BotNotification> builder)
    {
        builder.ToTable("BotNotifications", table =>
        {
            table.HasCheckConstraint("CK_BotNotifications_Attempts", "\"Attempts\" >= 0");
        });

        builder.HasKey(notification => notification.Id);

        builder.Property(notification => notification.Id)
            .UseIdentityByDefaultColumn();

        builder.Property(notification => notification.UserId)
            .IsRequired();

        builder.Property(notification => notification.BotAccountId)
            .IsRequired(false);

        builder.Property(notification => notification.NotificationType)
            .HasColumnName("BotNotificationTypeId")
            .IsRequired();

        builder.Property(notification => notification.Payload)
            .IsRequired()
            .HasColumnType("jsonb");

        builder.Property(notification => notification.Status)
            .HasColumnName("BotNotificationStatusId")
            .IsRequired();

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

        builder.HasOne<BotNotificationStatusLookup>()
            .WithMany()
            .HasForeignKey(notification => notification.Status)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<BotNotificationTypeLookup>()
            .WithMany()
            .HasForeignKey(notification => notification.NotificationType)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(notification => new { notification.Status, notification.NextAttemptAt })
            .HasDatabaseName("IX_BotNotifications_BotNotificationStatusId_NextAttemptAt");

        builder.HasIndex(notification => notification.NotificationType)
            .HasDatabaseName("IX_BotNotifications_BotNotificationTypeId");

        builder.HasIndex(notification => notification.UserId)
            .HasDatabaseName("IX_BotNotifications_UserId");

        builder.HasIndex(notification => notification.BotAccountId)
            .HasDatabaseName("IX_BotNotifications_BotAccountId");
    }
}

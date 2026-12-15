using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class BotAccountConfiguration : IEntityTypeConfiguration<BotAccount>
{
    public void Configure(EntityTypeBuilder<BotAccount> builder)
    {
        builder.ToTable("BotAccounts");

        builder.HasKey(account => account.Id);

        builder.Property(account => account.Id)
            .UseIdentityByDefaultColumn();

        builder.Property(account => account.UserId)
            .IsRequired();

        builder.Property(account => account.BotUserId)
            .IsRequired();

        builder.Property(account => account.BotChatId)
            .IsRequired();

        builder.Property(account => account.BotUsername)
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(account => account.IsNotificationsEnabled)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(account => account.LinkedAt)
            .IsRequired();

        builder.Property(account => account.LastInteractionAt)
            .IsRequired(false);

        builder.HasOne(account => account.User)
            .WithOne(user => user.BotAccount)
            .HasForeignKey<BotAccount>(account => account.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(account => account.UserId)
            .IsUnique()
            .HasDatabaseName("IX_BotAccounts_UserId");

        builder.HasIndex(account => account.BotUserId)
            .IsUnique()
            .HasDatabaseName("IX_BotAccounts_BotUserId");

        builder.HasIndex(account => account.BotChatId)
            .HasDatabaseName("IX_BotAccounts_BotChatId");
    }
}

using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetScope.Backend.Infrastructure.Data.Configurations;

public class BotLinkTokenConfiguration : IEntityTypeConfiguration<BotLinkToken>
{
    public void Configure(EntityTypeBuilder<BotLinkToken> builder)
    {
        builder.ToTable("BotLinkTokens");

        builder.HasKey(token => token.Id);

        builder.Property(token => token.Id)
            .UseIdentityByDefaultColumn();

        builder.Property(token => token.UserId)
            .IsRequired();

        builder.Property(token => token.TokenHash)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(token => token.CreatedAt)
            .IsRequired();

        builder.Property(token => token.ExpiresAt)
            .IsRequired();

        builder.Property(token => token.ConsumedAt)
            .IsRequired(false);

        builder.Property(token => token.RevokedAt)
            .IsRequired(false);

        builder.HasOne(token => token.User)
            .WithMany(user => user.BotLinkTokens)
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(token => token.TokenHash)
            .IsUnique()
            .HasDatabaseName("IX_BotLinkTokens_TokenHash");

        builder.HasIndex(token => new { token.UserId, token.ExpiresAt })
            .HasDatabaseName("IX_BotLinkTokens_UserId_ExpiresAt");
    }
}

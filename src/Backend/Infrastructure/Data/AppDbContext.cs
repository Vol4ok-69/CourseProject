using NetScope.Backend.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace NetScope.Backend.Infrastructure.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<Commit> Commits => Set<Commit>();

    public DbSet<Analysis> Analyses => Set<Analysis>();

    public DbSet<AnalysisResult> AnalysisResults => Set<AnalysisResult>();

    public DbSet<AnalysisStatusLookup> AnalysisStatuses => Set<AnalysisStatusLookup>();

    public DbSet<SeverityLookup> Severities => Set<SeverityLookup>();

    public DbSet<AnalyzerTypeLookup> AnalyzerTypes => Set<AnalyzerTypeLookup>();

    public DbSet<AnalysisRule> AnalysisRules => Set<AnalysisRule>();

    public DbSet<ProjectRuleSetting> ProjectRuleSettings => Set<ProjectRuleSetting>();

    public DbSet<BotAccount> BotAccounts => Set<BotAccount>();

    public DbSet<BotLinkToken> BotLinkTokens => Set<BotLinkToken>();

    public DbSet<BotNotification> BotNotifications => Set<BotNotification>();

    public DbSet<BotNotificationStatusLookup> BotNotificationStatuses => Set<BotNotificationStatusLookup>();

    public DbSet<BotNotificationTypeLookup> BotNotificationTypes => Set<BotNotificationTypeLookup>();
}

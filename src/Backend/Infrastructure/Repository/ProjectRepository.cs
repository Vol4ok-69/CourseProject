using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace NetScope.Backend.Infrastructure.Repository;

public class ProjectRepository(AppDbContext context) : IProjectRepository
{
    public async Task<Project?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await context.Projects
            .Include(project => project.Owner)
            .FirstOrDefaultAsync(project => project.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Project>> FindByExactNameAsync(string name, int? ownerId = null, CancellationToken cancellationToken = default)
    {
        var query = context.Projects
            .AsNoTracking()
            .Include(project => project.Owner)
            .Where(project => project.Name == name);

        if (ownerId.HasValue)
        {
            query = query.Where(project => project.OwnerId == ownerId.Value);
        }

        return await query
            .Take(2)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Project>> FindByNormalizedRepoUrlAsync(string normalizedRepoUrl, int? ownerId = null, CancellationToken cancellationToken = default)
    {
        var withSlash = normalizedRepoUrl + "/";
        var withGit = normalizedRepoUrl + ".git";
        var withGitSlash = normalizedRepoUrl + ".git/";

        var query = context.Projects
            .AsNoTracking()
            .Include(project => project.Owner)
            .Where(project => project.RepoUrl != null &&
                              (project.RepoUrl.ToLower() == normalizedRepoUrl ||
                               project.RepoUrl.ToLower() == withSlash ||
                               project.RepoUrl.ToLower() == withGit ||
                               project.RepoUrl.ToLower() == withGitSlash));

        if (ownerId.HasValue)
        {
            query = query.Where(project => project.OwnerId == ownerId.Value);
        }

        return await query
            .Take(2)
            .ToListAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<Project> Items, int TotalCount)> GetAllAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = context.Projects.AsNoTracking();
        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(project => project.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<IReadOnlyList<Project>> GetByOwnerIdAsync(int ownerId, CancellationToken cancellationToken = default)
    {
        return await context.Projects
            .AsNoTracking()
            .Where(project => project.OwnerId == ownerId)
            .OrderBy(project => project.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<Project> Items, int TotalCount)> GetByOwnerIdAsync(
        int ownerId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = context.Projects
            .AsNoTracking()
            .Where(project => project.OwnerId == ownerId);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(project => project.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<int> CountByOwnerIdAsync(int ownerId, CancellationToken cancellationToken = default)
    {
        return await context.Projects
            .AsNoTracking()
            .CountAsync(p => p.OwnerId == ownerId, cancellationToken);
    }

    public async Task AddAsync(Project project, CancellationToken cancellationToken = default)
    {
        try
        {
            await context.Projects.AddAsync(project, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception, "IX_Projects_OwnerId_Name"))
        {
            throw new InvalidOperationException("Проект с таким именем уже существует.", exception);
        }
    }

    public async Task UpdateAsync(Project project, CancellationToken cancellationToken = default)
    {
        try
        {
            context.Projects.Update(project);
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception, "IX_Projects_OwnerId_Name"))
        {
            throw new InvalidOperationException("Проект с таким именем уже существует.", exception);
        }
    }

    public async Task DeleteAsync(Project project, CancellationToken cancellationToken = default)
    {
        context.Projects.Remove(project);
        await context.SaveChangesAsync(cancellationToken);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception, string constraintName)
    {
        return exception.InnerException is Npgsql.PostgresException postgresException &&
               postgresException.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation &&
               (postgresException.ConstraintName == constraintName ||
                postgresException.ConstraintName?.Contains(constraintName, StringComparison.OrdinalIgnoreCase) == true);
    }
}

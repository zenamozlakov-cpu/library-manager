using Microsoft.EntityFrameworkCore;

namespace LibraryManager.Infrastructure;

public sealed class LibraryDbContextFactory(DbContextOptions<LibraryDbContext> options)
    : IDbContextFactory<LibraryDbContext>
{
    public LibraryDbContext CreateDbContext() => new(options);

    public Task<LibraryDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateDbContext());
    }
}

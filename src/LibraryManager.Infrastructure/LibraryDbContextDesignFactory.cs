using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LibraryManager.Infrastructure;

public sealed class LibraryDbContextDesignFactory : IDesignTimeDbContextFactory<LibraryDbContext>
{
    public LibraryDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("LIBRARY_MIGRATION_CONNECTION")
            ?? Environment.GetEnvironmentVariable("LIBRARY_DB_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=library_manager;Username=library_admin;Password=design-time";
        var options = new DbContextOptionsBuilder<LibraryDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new LibraryDbContext(options);
    }
}

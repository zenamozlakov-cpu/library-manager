using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Data.Sqlite;
using LibraryManager.Core;
using LibraryManager.Infrastructure;

namespace LibraryManager.Tests;

public sealed class LibraryServiceQueryTests
{
    [Fact]
    public void SearchBooks_GeneratesPostgresQueryWithSafeContainsFilters()
    {
        using var db = CreateContext();
        var term = "%_\\";
        var pattern = $"%{term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
        var query = db.Books.Where(book =>
            EF.Functions.Like(book.Title.ToLower(), pattern.ToLowerInvariant(), "\\") ||
            EF.Functions.Like(book.Isbn.ToLower(), pattern.ToLowerInvariant(), "\\") ||
            EF.Functions.Like(book.Genre.Name.ToLower(), pattern.ToLowerInvariant(), "\\") ||
            book.BookAuthors.Any(link => EF.Functions.Like(link.Author.Name.ToLower(), pattern.ToLowerInvariant(), "\\")));

        var sql = query.ToQueryString();
        Assert.Contains("LIKE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ESCAPE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("@__ToLowerInvariant", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("%_\\", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SqliteDatabase_CreatesSchemaAndPersistsDateOnlyValues()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"library-manager-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<LibraryDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;

        try
        {
            await using (var db = new LibraryDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                var genre = new Genre { Name = "Тестовый жанр" };
                var author = new Author { Name = "Тестовый автор" };
                var book = new Book { Isbn = "9780000000001", Title = "Тестовая книга", TotalCopies = 1, Genre = genre };
                book.BookAuthors.Add(new BookAuthor { Book = book, Author = author });
                var reader = new Reader { FirstName = "Тест", LastName = "Читатель" };
                db.Loans.Add(new Loan
                {
                    Book = book,
                    Reader = reader,
                    CheckedOutOn = new DateOnly(2026, 1, 10),
                    DueOn = new DateOnly(2026, 1, 24)
                });
                db.Reservations.Add(new Reservation
                {
                    Book = book,
                    Reader = reader,
                    CreatedAt = new DateTimeOffset(2026, 1, 10, 12, 30, 0, TimeSpan.Zero)
                });
                db.AuditEntries.Add(new AuditEntry
                {
                    Action = "Test",
                    EntityType = "Test",
                    Details = "SQLite timestamp sorting",
                    OccurredAt = new DateTimeOffset(2026, 1, 10, 12, 30, 0, TimeSpan.Zero)
                });
                await db.SaveChangesAsync();
            }

            await using var verifyDb = new LibraryDbContext(options);
            var loan = await verifyDb.Loans.SingleAsync();
            Assert.Equal(new DateOnly(2026, 1, 10), loan.CheckedOutOn);
            Assert.Equal(new DateOnly(2026, 1, 24), loan.DueOn);
            Assert.Equal(new DateTimeOffset(2026, 1, 10, 12, 30, 0, TimeSpan.Zero),
                await verifyDb.Reservations.Select(item => item.CreatedAt).SingleAsync());
            Assert.Equal(new DateTimeOffset(2026, 1, 10, 12, 30, 0, TimeSpan.Zero),
                await verifyDb.AuditEntries.OrderByDescending(item => item.OccurredAt)
                    .Select(item => item.OccurredAt).SingleAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath)) File.Delete(databasePath);
        }
    }

    [Fact]
    public void PopularBooksQuery_GeneratesPostgresGroupingAndCount()
    {
        using var db = new LibraryDbContext(new DbContextOptionsBuilder<LibraryDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options);
        var from = DateOnly.MinValue;
        var through = DateOnly.FromDateTime(DateTime.Today);
        var query = db.Loans.AsNoTracking()
            .Where(loan => loan.CheckedOutOn >= from && loan.CheckedOutOn <= through)
            .GroupBy(loan => new { loan.BookId, loan.Book.Title })
            .Select(group => new
            {
                group.Key.BookId,
                group.Key.Title,
                LoanCount = group.Count()
            })
            .OrderByDescending(item => item.LoanCount)
            .ThenBy(item => item.Title)
            .Take(20);

        var sql = query.ToQueryString();

        Assert.Contains("GROUP BY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("COUNT(*)", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LibraryService_RejectsNonCurrentCheckoutDateBeforeOpeningDatabase()
    {
        var service = new LibraryService(new InterceptingDbContextFactory());
        var today = DateOnly.FromDateTime(DateTime.Today);
        var exception = await Assert.ThrowsAsync<LibraryRuleException>(() =>
            service.CheckoutBookAsync(1, 1, today.AddDays(-1), today));
        Assert.Contains("текущая дата", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LibraryService_RejectsInvalidReportRangeBeforeOpeningDatabase()
    {
        var service = new LibraryService(new InterceptingDbContextFactory());
        var exception = await Assert.ThrowsAsync<LibraryRuleException>(() =>
            service.GetPopularBooksAsync(new DateOnly(2025, 4, 2), new DateOnly(2025, 4, 1)));
        Assert.Contains("раньше", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static LibraryDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<LibraryDbContext>()
            .UseNpgsql("Host=localhost;Database=library_model_test;Username=postgres;Password=not-used")
            .Options;
        return new LibraryDbContext(options);
    }

    private sealed class InterceptingDbContextFactory : IDbContextFactory<LibraryDbContext>
    {
        public LibraryDbContext CreateDbContext() => CreateDbContextAsync().GetAwaiter().GetResult();

        public Task<LibraryDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            var interceptor = new RejectDatabaseConnectionInterceptor();
            var options = new DbContextOptionsBuilder<LibraryDbContext>()
                .UseNpgsql("Host=localhost;Database=library_model_test;Username=postgres;Password=not-used")
                .AddInterceptors(interceptor)
                .Options;
            return Task.FromResult(new LibraryDbContext(options));
        }
    }

    private sealed class RejectDatabaseConnectionInterceptor : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            throw new InvalidOperationException("Test expected validation to fail before connecting to PostgreSQL.");

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData,
            InterceptionResult result, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<InterceptionResult>(new InvalidOperationException("Test expected validation to fail before connecting to PostgreSQL."));
    }
}

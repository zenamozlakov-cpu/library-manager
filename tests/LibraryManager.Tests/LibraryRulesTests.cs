using LibraryManager.Core;
using Microsoft.EntityFrameworkCore;
using LibraryManager.Infrastructure;

namespace LibraryManager.Tests;

public sealed class LibraryRulesTests
{
    [Fact]
    public void NormalizeIsbn_TrimsSpacesAndHyphens()
    {
        var normalized = LibraryRules.NormalizeIsbn(" 978-5-111-22222-3 ");
        Assert.Equal("9785111222223", normalized);
    }

    [Theory]
    [InlineData("", "Автор", "Детектив", 5)]
    [InlineData("Книга", " ", "Детектив", 5)]
    [InlineData("Книга", "Автор", " ", 5)]
    [InlineData("Книга", "Автор", "Детектив", 0)]
    public void ValidateBook_RejectsInvalidRequiredFieldsAndCopies(string title, string authors, string genre, int copies)
    {
        Assert.Throws<LibraryRuleException>(() => LibraryRules.ValidateBook(title, "978-5-111-22222-3", authors, genre, 2024, copies));
    }

    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(5, 2, true)]
    [InlineData(0, 0, false)]
    [InlineData(2, 3, false)]
    public void ValidateCopyCount_EnsuresPositiveCopiesAndNotLessThanLoans(int totalCopies, int activeLoans, bool shouldPass)
    {
        if (shouldPass) LibraryRules.ValidateCopyCount(totalCopies, activeLoans);
        else Assert.Throws<LibraryRuleException>(() => LibraryRules.ValidateCopyCount(totalCopies, activeLoans));
    }

    [Fact]
    public void ValidateReader_RejectsMissingNames() =>
        Assert.Throws<LibraryRuleException>(() => LibraryRules.ValidateReader("Иван", " "));

    [Fact]
    public void ValidateLoanWindow_RequiresDueDateAfterCheckout()
    {
        var checkout = new DateOnly(2025, 4, 10);
        Assert.Throws<LibraryRuleException>(() => LibraryRules.ValidateLoanWindow(checkout, checkout));
        Assert.Throws<LibraryRuleException>(() => LibraryRules.ValidateLoanWindow(checkout, checkout.AddDays(-1)));
        LibraryRules.ValidateLoanWindow(checkout, checkout.AddDays(1));
    }

    [Fact]
    public void IsOverdue_RequiresUnreturnedLoanAndPastDueDate()
    {
        var today = new DateOnly(2025, 4, 10);
        Assert.True(LibraryRules.IsOverdue(new DateOnly(2025, 4, 9), null, today));
        Assert.False(LibraryRules.IsOverdue(today, null, today));
        Assert.False(LibraryRules.IsOverdue(new DateOnly(2025, 4, 1), today, today));
    }

    [Fact]
    public void EfModel_MapsPostgresTablesColumnsConstraintsAndIndexes()
    {
        var options = new DbContextOptionsBuilder<LibraryDbContext>()
            .UseNpgsql("Host=localhost;Database=library_model_test;Username=postgres;Password=not-used")
            .Options;
        using var db = new LibraryDbContext(options);
        var model = db.Model;

        Assert.Equal(8, model.GetEntityTypes().Count());
        Assert.Equal("books", model.FindEntityType(typeof(Book))!.GetTableName());
        Assert.Equal("id", model.FindEntityType(typeof(Book))!.FindProperty(nameof(Book.Id))!.GetColumnName());
        Assert.Equal("checked_out_on", model.FindEntityType(typeof(Loan))!.FindProperty(nameof(Loan.CheckedOutOn))!.GetColumnName());
        Assert.Equal("audit_entries", model.FindEntityType(typeof(AuditEntry))!.GetTableName());

        var bookIndexes = model.FindEntityType(typeof(Book))!.GetIndexes();
        Assert.Contains(bookIndexes, index => !index.IsUnique && index.Properties.Single().Name == nameof(Book.Title)
            && index.GetDatabaseName() == "ix_books_title");
        var readerIndexes = model.FindEntityType(typeof(Reader))!.GetIndexes();
        Assert.Contains(readerIndexes, index => index.Properties.Select(property => property.Name).SequenceEqual([nameof(Reader.LastName), nameof(Reader.FirstName)])
            && index.GetDatabaseName() == "ix_readers_name");
        var loanIndexes = model.FindEntityType(typeof(Loan))!.GetIndexes();
        Assert.Contains(loanIndexes, index => index.IsUnique && index.GetFilter() == "returned_on IS NULL");
        var reservationIndexes = model.FindEntityType(typeof(Reservation))!.GetIndexes();
        Assert.Contains(reservationIndexes, index => index.IsUnique && index.GetFilter() == "cancelled_at IS NULL AND fulfilled_at IS NULL");
    }
}

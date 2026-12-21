namespace LibraryManager.Core;

public sealed class LibraryRuleException(string message) : Exception(message);

public static class LibraryRules
{
    public static string RequireText(string? value, string fieldName)
    {
        var normalized = value?.Trim();
        return string.IsNullOrWhiteSpace(normalized)
            ? throw new LibraryRuleException($"{fieldName} must not be empty.")
            : normalized;
    }

    public static string NormalizeIsbn(string? isbn)
    {
        var value = RequireText(isbn, "ISBN");
        return value.Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .ToUpperInvariant();
    }

    public static void ValidateBook(
        string? title,
        string? isbn,
        string? authors,
        string? genre,
        int? publishedYear,
        int totalCopies)
    {
        _ = RequireText(title, "Title");
        _ = NormalizeIsbn(isbn);
        _ = RequireText(authors, "Author");
        _ = RequireText(genre, "Genre");
        ValidateCopyCount(totalCopies, activeLoans: 0);

        if (publishedYear is <= 0 or > 9999)
            throw new LibraryRuleException("Publication year must be between 1 and 9999.");
    }

    public static void ValidateReader(string? firstName, string? lastName)
    {
        _ = RequireText(firstName, "First name");
        _ = RequireText(lastName, "Last name");
    }

    public static void ValidateCopyCount(int totalCopies, int activeLoans)
    {
        if (totalCopies < 1)
            throw new LibraryRuleException("A book must have at least one copy.");
        if (activeLoans < 0)
            throw new ArgumentOutOfRangeException(nameof(activeLoans));
        if (totalCopies < activeLoans)
            throw new LibraryRuleException("Total copies cannot be less than the number currently on loan.");
    }

    public static void ValidateLoanWindow(DateOnly checkedOutOn, DateOnly dueOn)
    {
        if (dueOn <= checkedOutOn)
            throw new LibraryRuleException("The due date must be later than the checkout date.");
    }

    public static bool IsOverdue(DateOnly dueOn, DateOnly? returnedOn, DateOnly today) =>
        returnedOn is null && dueOn < today;
}

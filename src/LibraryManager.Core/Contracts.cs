namespace LibraryManager.Core;

public sealed record BookInput(
    string Title,
    string Isbn,
    string Authors,
    string Genre,
    int? PublishedYear,
    int TotalCopies);

public sealed record BookListItem(
    int Id,
    string Isbn,
    string Title,
    string Authors,
    string Genre,
    int? PublishedYear,
    int TotalCopies,
    int AvailableCopies);

public sealed record ReaderInput(
    string FirstName,
    string LastName,
    string? Email,
    string? Phone);

public sealed record ReaderListItem(
    int Id,
    string FirstName,
    string LastName,
    string? Email,
    string? Phone,
    DateTimeOffset RegisteredAt)
{
    public string FullName => $"{FirstName} {LastName}";
}

public sealed record LoanListItem(
    int Id,
    int BookId,
    string BookTitle,
    int ReaderId,
    string ReaderName,
    DateOnly CheckedOutOn,
    DateOnly DueOn,
    DateOnly? ReturnedOn,
    bool IsOverdue);

public sealed record DebtorListItem(
    int LoanId,
    string ReaderName,
    string? Email,
    string? Phone,
    string BookTitle,
    DateOnly DueOn,
    int DaysOverdue);

public sealed record ReservationListItem(
    int Id,
    string BookTitle,
    string ReaderName,
    DateTimeOffset CreatedAt,
    string Status);

public sealed record PopularBookItem(int BookId, string Title, int LoanCount);

public sealed record AuditListItem(
    int Id,
    DateTimeOffset OccurredAt,
    string Action,
    string EntityType,
    int? EntityId,
    string Details);

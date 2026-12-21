using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using LibraryManager.Core;

namespace LibraryManager.Infrastructure;

public sealed class LibraryService(IDbContextFactory<LibraryDbContext> contextFactory)
{
    public async Task<IReadOnlyList<BookListItem>> SearchBooksAsync(string? query, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var books = db.Books.AsNoTracking().AsQueryable();
        var term = query?.Trim();
        if (!string.IsNullOrWhiteSpace(term))
        {
            var pattern = $"%{EscapeLikePattern(term).ToLowerInvariant()}%";
            books = books.Where(book =>
                EF.Functions.Like(book.Title.ToLower(), pattern, "\\") ||
                EF.Functions.Like(book.Isbn.ToLower(), pattern, "\\") ||
                EF.Functions.Like(book.Genre.Name.ToLower(), pattern, "\\") ||
                book.BookAuthors.Any(link => EF.Functions.Like(link.Author.Name.ToLower(), pattern, "\\")));
        }

        var records = await books
            .OrderBy(book => book.Title)
            .Select(book => new
            {
                book.Id,
                book.Isbn,
                book.Title,
                Genre = book.Genre.Name,
                book.PublishedYear,
                book.TotalCopies,
                ActiveLoans = book.Loans.Count(loan => loan.ReturnedOn == null)
            })
            .ToListAsync(ct);

        if (records.Count == 0) return [];

        var bookIds = records.Select(record => record.Id).ToArray();
        var authorRows = await db.BookAuthors.AsNoTracking()
            .Where(link => bookIds.Contains(link.BookId))
            .OrderBy(link => link.Author.Name)
            .Select(link => new { link.BookId, AuthorName = link.Author.Name })
            .ToListAsync(ct);
        var authorsByBookId = authorRows.GroupBy(row => row.BookId)
            .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(row => row.AuthorName)));

        return records.Select(record => new BookListItem(record.Id, record.Isbn, record.Title,
            authorsByBookId.GetValueOrDefault(record.Id, string.Empty), record.Genre, record.PublishedYear,
            record.TotalCopies, record.TotalCopies - record.ActiveLoans)).ToList();
    }

    public async Task SaveBookAsync(int? id, BookInput input, CancellationToken ct = default)
    {
        LibraryRules.ValidateBook(input.Title, input.Isbn, input.Authors, input.Genre, input.PublishedYear, input.TotalCopies);
        var normalizedIsbn = LibraryRules.NormalizeIsbn(input.Isbn);
        if (normalizedIsbn.Length > 32) throw new LibraryRuleException("ISBN не должен превышать 32 символа.");
        var authors = input.Authors.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (authors.Length == 0) throw new LibraryRuleException("Укажите автора книги.");

        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (id is not null) await LockBookAsync(db, id.Value, ct);

        Book book;
        if (id is null)
        {
            book = new Book { Isbn = normalizedIsbn, Title = input.Title.Trim(), TotalCopies = input.TotalCopies };
            db.Books.Add(book);
        }
        else
        {
            book = await db.Books.Include(item => item.BookAuthors).ThenInclude(link => link.Author)
                .Include(item => item.Genre).SingleOrDefaultAsync(item => item.Id == id.Value, ct)
                ?? throw new LibraryRuleException("Книга не найдена.");
            var activeLoans = await db.Loans.CountAsync(loan => loan.BookId == book.Id && loan.ReturnedOn == null, ct);
            LibraryRules.ValidateCopyCount(input.TotalCopies, activeLoans);
            book.Isbn = normalizedIsbn;
            book.Title = input.Title.Trim();
            book.TotalCopies = input.TotalCopies;
        }

        var genreName = LibraryRules.RequireText(input.Genre, "Жанр");
        var genre = await db.Genres.SingleOrDefaultAsync(item => item.Name.ToLower() == genreName.ToLower(), ct);
        if (genre is null) { genre = new Genre { Name = genreName }; db.Genres.Add(genre); }
        book.Genre = genre;
        book.PublishedYear = input.PublishedYear;

        var authorKeys = authors.Select(name => name.ToLower()).ToArray();
        var authorsByName = await db.Authors
            .Where(author => authorKeys.Contains(author.Name.ToLower()))
            .ToDictionaryAsync(author => author.Name.ToLower(), ct);
        var resolvedAuthors = new List<Author>(authors.Length);
        foreach (var authorName in authors)
        {
            var key = authorName.ToLower();
            if (!authorsByName.TryGetValue(key, out var author))
            {
                author = new Author { Name = authorName };
                db.Authors.Add(author);
            }
            resolvedAuthors.Add(author);
        }

        var existingLinks = book.BookAuthors.ToList();

        foreach (var oldLink in existingLinks)
        {
            var stillSelected = resolvedAuthors.Any(author => ReferenceEquals(author, oldLink.Author)
                || (author.Id != 0 && author.Id == oldLink.AuthorId));
            if (!stillSelected) db.BookAuthors.Remove(oldLink);
        }
        foreach (var author in resolvedAuthors)
        {
            var alreadyLinked = book.BookAuthors.Any(link => ReferenceEquals(link.Author, author)
                || (author.Id != 0 && link.AuthorId == author.Id));
            if (!alreadyLinked) book.BookAuthors.Add(new BookAuthor { Book = book, Author = author });
        }

        db.AuditEntries.Add(new AuditEntry
        {
            Action = id is null ? "Создание книги" : "Изменение книги", EntityType = nameof(Book),
            EntityId = id, Details = $"{book.Title} · {string.Join(", ", authors)}"
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task DeleteBookAsync(int id, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var book = await db.Books.SingleOrDefaultAsync(item => item.Id == id, ct)
            ?? throw new LibraryRuleException("Книга не найдена.");
        if (await db.Loans.AnyAsync(loan => loan.BookId == id, ct) || await db.Reservations.AnyAsync(reservation => reservation.BookId == id, ct))
            throw new LibraryRuleException("Нельзя удалить книгу с историей выдач или бронирований.");
        db.Books.Remove(book);
        db.AuditEntries.Add(new AuditEntry { Action = "Удаление книги", EntityType = nameof(Book), EntityId = id, Details = book.Title });
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ReaderListItem>> SearchReadersAsync(string? query, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var readers = db.Readers.AsNoTracking().AsQueryable();
        var term = query?.Trim();
        if (!string.IsNullOrWhiteSpace(term))
        {
            var pattern = $"%{EscapeLikePattern(term).ToLowerInvariant()}%";
            readers = readers.Where(reader => EF.Functions.Like(reader.FirstName.ToLower(), pattern, "\\")
                || EF.Functions.Like(reader.LastName.ToLower(), pattern, "\\")
                || EF.Functions.Like((reader.FirstName + " " + reader.LastName).ToLower(), pattern, "\\")
                || (reader.Email != null && EF.Functions.Like(reader.Email.ToLower(), pattern, "\\"))
                || (reader.Phone != null && EF.Functions.Like(reader.Phone.ToLower(), pattern, "\\")));
        }
        return await readers.OrderBy(reader => reader.LastName).ThenBy(reader => reader.FirstName)
            .Select(reader => new ReaderListItem(reader.Id, reader.FirstName, reader.LastName, reader.Email, reader.Phone, reader.RegisteredAt))
            .ToListAsync(ct);
    }

    public async Task SaveReaderAsync(int? id, ReaderInput input, CancellationToken ct = default)
    {
        LibraryRules.ValidateReader(input.FirstName, input.LastName);
        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (email is not null && (email.Length > 320 || !email.Contains('@', StringComparison.Ordinal)))
            throw new LibraryRuleException("Введите корректный адрес электронной почты или оставьте поле пустым.");
        var phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
        if (phone?.Length > 40) throw new LibraryRuleException("Телефон не должен превышать 40 символов.");
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        Reader reader;
        if (id is null)
        {
            reader = new Reader { FirstName = input.FirstName.Trim(), LastName = input.LastName.Trim(), Email = email, Phone = phone };
            db.Readers.Add(reader);
        }
        else
        {
            reader = await db.Readers.SingleOrDefaultAsync(item => item.Id == id.Value, ct)
                ?? throw new LibraryRuleException("Читатель не найден.");
            reader.FirstName = input.FirstName.Trim(); reader.LastName = input.LastName.Trim(); reader.Email = email; reader.Phone = phone;
        }
        db.AuditEntries.Add(new AuditEntry
        {
            Action = id is null ? "Создание читателя" : "Изменение читателя", EntityType = nameof(Reader), EntityId = id,
            Details = $"{reader.FirstName} {reader.LastName}"
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteReaderAsync(int id, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var reader = await db.Readers.SingleOrDefaultAsync(item => item.Id == id, ct)
            ?? throw new LibraryRuleException("Читатель не найден.");
        if (await db.Loans.AnyAsync(loan => loan.ReaderId == id, ct) || await db.Reservations.AnyAsync(reservation => reservation.ReaderId == id, ct))
            throw new LibraryRuleException("Нельзя удалить читателя с историей выдач или бронирований.");
        db.Readers.Remove(reader);
        db.AuditEntries.Add(new AuditEntry { Action = "Удаление читателя", EntityType = nameof(Reader), EntityId = id, Details = $"{reader.FirstName} {reader.LastName}" });
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<LoanListItem>> GetLoansAsync(bool activeOnly = true, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var loans = db.Loans.AsNoTracking().AsQueryable();
        if (activeOnly) loans = loans.Where(loan => loan.ReturnedOn == null);
        var today = DateOnly.FromDateTime(DateTime.Today);
        return await loans.OrderByDescending(loan => loan.CheckedOutOn)
            .Select(loan => new LoanListItem(loan.Id, loan.BookId, loan.Book.Title, loan.ReaderId,
                loan.Reader.FirstName + " " + loan.Reader.LastName, loan.CheckedOutOn, loan.DueOn, loan.ReturnedOn,
                loan.ReturnedOn == null && loan.DueOn < today)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DebtorListItem>> GetDebtorsAsync(DateOnly today, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        return await db.Loans.AsNoTracking().Where(loan => loan.ReturnedOn == null && loan.DueOn < today)
            .OrderBy(loan => loan.DueOn)
            .Select(loan => new DebtorListItem(loan.Id, loan.Reader.FirstName + " " + loan.Reader.LastName,
                loan.Reader.Email, loan.Reader.Phone, loan.Book.Title, loan.DueOn, today.DayNumber - loan.DueOn.DayNumber))
            .ToListAsync(ct);
    }

    public async Task CheckoutBookAsync(int bookId, int readerId, DateOnly checkedOutOn, DateOnly dueOn, CancellationToken ct = default)
    {
        if (checkedOutOn != DateOnly.FromDateTime(DateTime.Today))
            throw new LibraryRuleException("Дату выдачи задаёт текущая дата системы.");
        LibraryRules.ValidateLoanWindow(checkedOutOn, dueOn);

        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockBookAsync(db, bookId, ct);
        var book = await db.Books.SingleOrDefaultAsync(item => item.Id == bookId, ct)
            ?? throw new LibraryRuleException("Книга не найдена.");
        if (!await db.Readers.AnyAsync(reader => reader.Id == readerId, ct)) throw new LibraryRuleException("Читатель не найден.");
        var onLoan = await db.Loans.CountAsync(loan => loan.BookId == bookId && loan.ReturnedOn == null, ct);
        if (onLoan >= book.TotalCopies) throw new LibraryRuleException("Нет доступных экземпляров этой книги.");
        if (await db.Loans.AnyAsync(loan => loan.ReaderId == readerId && loan.BookId == bookId && loan.ReturnedOn == null, ct))
            throw new LibraryRuleException("Эта книга уже выдана выбранному читателю.");
        var nextReservation = await db.Reservations.Where(reservation => reservation.BookId == bookId && reservation.CancelledAt == null && reservation.FulfilledAt == null)
            .OrderBy(reservation => reservation.CreatedAt).ThenBy(reservation => reservation.Id).FirstOrDefaultAsync(ct);
        if (nextReservation is not null && nextReservation.ReaderId != readerId)
            throw new LibraryRuleException("Сначала выдайте книгу читателю, который раньше забронировал её.");
        if (nextReservation is not null)
            nextReservation.FulfilledAt = DateTimeOffset.UtcNow;
        var loan = new Loan { BookId = bookId, ReaderId = readerId, CheckedOutOn = checkedOutOn, DueOn = dueOn };
        db.Loans.Add(loan);
        db.AuditEntries.Add(new AuditEntry { Action = "Выдача книги", EntityType = nameof(Loan), Details = $"Книга {bookId} · читатель {readerId} · до {dueOn:yyyy-MM-dd}" });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task ReturnBookAsync(int loanId, DateOnly returnedOn, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockLoanAsync(db, loanId, ct);
        var loan = await db.Loans.Include(item => item.Book).SingleOrDefaultAsync(item => item.Id == loanId, ct)
            ?? throw new LibraryRuleException("Запись о выдаче не найдена.");
        if (loan.ReturnedOn is not null) throw new LibraryRuleException("Эта книга уже возвращена.");
        if (returnedOn < loan.CheckedOutOn) throw new LibraryRuleException("Дата возврата не может быть раньше даты выдачи.");
        loan.ReturnedOn = returnedOn;
        db.AuditEntries.Add(new AuditEntry { Action = "Возврат книги", EntityType = nameof(Loan), EntityId = loan.Id, Details = $"{loan.Book.Title} · {returnedOn:yyyy-MM-dd}" });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task ReserveBookAsync(int bookId, int readerId, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockBookAsync(db, bookId, ct);
        var book = await db.Books.SingleOrDefaultAsync(item => item.Id == bookId, ct) ?? throw new LibraryRuleException("Книга не найдена.");
        if (!await db.Readers.AnyAsync(reader => reader.Id == readerId, ct)) throw new LibraryRuleException("Читатель не найден.");
        var onLoan = await db.Loans.CountAsync(loan => loan.BookId == bookId && loan.ReturnedOn == null, ct);
        if (onLoan < book.TotalCopies && !await db.Reservations.AnyAsync(reservation => reservation.BookId == bookId && reservation.CancelledAt == null && reservation.FulfilledAt == null, ct))
            throw new LibraryRuleException("Книга доступна — её можно выдать без бронирования.");
        if (await db.Reservations.AnyAsync(reservation => reservation.BookId == bookId && reservation.ReaderId == readerId && reservation.CancelledAt == null && reservation.FulfilledAt == null, ct))
            throw new LibraryRuleException("У читателя уже есть активное бронирование этой книги.");
        db.Reservations.Add(new Reservation { BookId = bookId, ReaderId = readerId });
        db.AuditEntries.Add(new AuditEntry { Action = "Бронирование книги", EntityType = nameof(Reservation), Details = $"Книга {bookId} · читатель {readerId}" });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<ReservationListItem>> GetReservationsAsync(CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        return await db.Reservations.AsNoTracking().OrderBy(reservation => reservation.CreatedAt)
            .Select(reservation => new ReservationListItem(reservation.Id, reservation.Book.Title,
                reservation.Reader.FirstName + " " + reservation.Reader.LastName, reservation.CreatedAt,
                reservation.CancelledAt != null ? "Отменена" : reservation.FulfilledAt != null ? "Выдана" : "Ожидает"))
            .ToListAsync(ct);
    }

    public async Task CancelReservationAsync(int reservationId, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockReservationAsync(db, reservationId, ct);
        var reservation = await db.Reservations.SingleOrDefaultAsync(item => item.Id == reservationId, ct)
            ?? throw new LibraryRuleException("Бронирование не найдено.");
        if (reservation.CancelledAt is not null || reservation.FulfilledAt is not null)
            throw new LibraryRuleException("Отменить можно только ожидающее бронирование.");
        reservation.CancelledAt = DateTimeOffset.UtcNow;
        db.AuditEntries.Add(new AuditEntry { Action = "Отмена бронирования", EntityType = nameof(Reservation), EntityId = reservation.Id, Details = $"Книга {reservation.BookId} · читатель {reservation.ReaderId}" });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<PopularBookItem>> GetPopularBooksAsync(DateOnly from, DateOnly through, int count = 20, CancellationToken ct = default)
    {
        if (through < from) throw new LibraryRuleException("Окончание периода не может быть раньше его начала.");
        if (count is < 1 or > 100) throw new LibraryRuleException("Количество результатов должно быть от 1 до 100.");
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var results = await db.Loans.AsNoTracking()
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
            .Take(count)
            .ToListAsync(ct);

        return results.Select(item => new PopularBookItem(item.BookId, item.Title, item.LoanCount)).ToList();
    }

    public async Task<IReadOnlyList<AuditListItem>> GetHistoryAsync(int count = 500, CancellationToken ct = default)
    {
        if (count is < 1 or > 1000) throw new LibraryRuleException("Количество записей истории должно быть от 1 до 1000.");
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        return await db.AuditEntries.AsNoTracking().OrderByDescending(entry => entry.OccurredAt).Take(count)
            .Select(entry => new AuditListItem(entry.Id, entry.OccurredAt, entry.Action, entry.EntityType, entry.EntityId, entry.Details))
            .ToListAsync(ct);
    }

    public async Task<(int Books, int Readers, int ActiveLoans, int OverdueLoans)> GetStatisticsAsync(DateOnly today, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var books = await db.Books.CountAsync(ct);
        var readers = await db.Readers.CountAsync(ct);
        var active = db.Loans.Where(loan => loan.ReturnedOn == null);
        var activeLoans = await active.CountAsync(ct);
        var overdue = await active.CountAsync(loan => loan.DueOn < today, ct);
        return (books, readers, activeLoans, overdue);
    }

    public async Task<IReadOnlyList<string>> GetAuthorsAsync(CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        return await db.Authors.AsNoTracking().OrderBy(author => author.Name).Select(author => author.Name).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<string>> GetGenresAsync(CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        return await db.Genres.AsNoTracking().OrderBy(genre => genre.Name).Select(genre => genre.Name).ToListAsync(ct);
    }

    private static string EscapeLikePattern(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    private static async Task LockBookAsync(LibraryDbContext db, int id, CancellationToken ct)
    {
        await LockRowAsync(db, "books", id, ct);
    }

    private static async Task LockLoanAsync(LibraryDbContext db, int id, CancellationToken ct)
    {
        await LockRowAsync(db, "loans", id, ct);
    }

    private static async Task LockReservationAsync(LibraryDbContext db, int id, CancellationToken ct)
    {
        await LockRowAsync(db, "reservations", id, ct);
    }

    private static async Task LockRowAsync(LibraryDbContext db, string tableName, int id, CancellationToken ct)
    {
        if (db.Database.IsSqlite()) return;

        var connection = db.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = $"SELECT 1 FROM {tableName} WHERE id = @id FOR UPDATE";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@id";
        parameter.Value = id;
        command.Parameters.Add(parameter);
        await command.ExecuteScalarAsync(ct);
    }
}

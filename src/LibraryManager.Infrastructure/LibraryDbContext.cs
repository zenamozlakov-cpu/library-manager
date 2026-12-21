using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using LibraryManager.Core;

namespace LibraryManager.Infrastructure;

public sealed class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : DbContext(options)
{
    public DbSet<Book> Books => Set<Book>();
    public DbSet<Author> Authors => Set<Author>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<BookAuthor> BookAuthors => Set<BookAuthor>();
    public DbSet<Reader> Readers => Set<Reader>();
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsSqlite())
        {
            var dateConverter = new ValueConverter<DateOnly, string>(
                value => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                value => DateOnly.Parse(value, CultureInfo.InvariantCulture));
            var nullableDateConverter = new ValueConverter<DateOnly?, string?>(
                value => value.HasValue ? value.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
                value => value == null ? null : DateOnly.Parse(value, CultureInfo.InvariantCulture));
            var dateTimeOffsetConverter = new ValueConverter<DateTimeOffset, long>(
                value => value.UtcTicks,
                value => new DateTimeOffset(value, TimeSpan.Zero));
            var nullableDateTimeOffsetConverter = new ValueConverter<DateTimeOffset?, long?>(
                value => value.HasValue ? value.Value.UtcTicks : null,
                value => value.HasValue ? new DateTimeOffset(value.Value, TimeSpan.Zero) : null);

            foreach (var property in modelBuilder.Model.GetEntityTypes()
                .SelectMany(entity => entity.GetProperties()))
            {
                if (property.ClrType == typeof(DateOnly))
                    property.SetValueConverter(dateConverter);
                else if (property.ClrType == typeof(DateOnly?))
                    property.SetValueConverter(nullableDateConverter);
                else if (property.ClrType == typeof(DateTimeOffset))
                    property.SetValueConverter(dateTimeOffsetConverter);
                else if (property.ClrType == typeof(DateTimeOffset?))
                    property.SetValueConverter(nullableDateTimeOffsetConverter);
            }
        }

        modelBuilder.Entity<Book>(entity =>
        {
            entity.ToTable("books", table =>
            {
                table.HasCheckConstraint("ck_books_total_copies_positive", "total_copies > 0");
                table.HasCheckConstraint("ck_books_published_year", "published_year IS NULL OR published_year BETWEEN 1 AND 9999");
            });
            entity.Property(book => book.Id).HasColumnName("id");
            entity.Property(book => book.Isbn).HasColumnName("isbn").HasMaxLength(32).IsRequired();
            entity.Property(book => book.Title).HasColumnName("title").HasMaxLength(300).IsRequired();
            entity.Property(book => book.PublishedYear).HasColumnName("published_year");
            entity.Property(book => book.TotalCopies).HasColumnName("total_copies");
            entity.Property(book => book.GenreId).HasColumnName("genre_id");
            entity.HasIndex(book => book.Title).HasDatabaseName("ix_books_title");
            entity.HasIndex(book => book.Isbn).IsUnique();
            entity.HasOne(book => book.Genre).WithMany(genre => genre.Books)
                .HasForeignKey(book => book.GenreId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Author>(entity =>
        {
            entity.ToTable("authors");
            entity.Property(author => author.Id).HasColumnName("id");
            entity.Property(author => author.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.HasIndex(author => author.Name).IsUnique();
        });

        modelBuilder.Entity<Genre>(entity =>
        {
            entity.ToTable("genres");
            entity.Property(genre => genre.Id).HasColumnName("id");
            entity.Property(genre => genre.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            entity.HasIndex(genre => genre.Name).IsUnique();
        });

        modelBuilder.Entity<BookAuthor>(entity =>
        {
            entity.ToTable("book_authors");
            entity.HasKey(link => new { link.BookId, link.AuthorId });
            entity.Property(link => link.BookId).HasColumnName("book_id");
            entity.Property(link => link.AuthorId).HasColumnName("author_id");
            entity.HasOne(link => link.Book).WithMany(book => book.BookAuthors)
                .HasForeignKey(link => link.BookId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(link => link.Author).WithMany(author => author.BookAuthors)
                .HasForeignKey(link => link.AuthorId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Reader>(entity =>
        {
            entity.ToTable("readers");
            entity.Property(reader => reader.Id).HasColumnName("id");
            entity.Property(reader => reader.FirstName).HasColumnName("first_name").HasMaxLength(120).IsRequired();
            entity.Property(reader => reader.LastName).HasColumnName("last_name").HasMaxLength(120).IsRequired();
            entity.Property(reader => reader.Email).HasColumnName("email").HasMaxLength(320);
            entity.Property(reader => reader.Phone).HasColumnName("phone").HasMaxLength(40);
            entity.Property(reader => reader.RegisteredAt).HasColumnName("registered_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(reader => new { reader.LastName, reader.FirstName }).HasDatabaseName("ix_readers_name");
        });

        modelBuilder.Entity<Loan>(entity =>
        {
            entity.ToTable("loans", table => table.HasCheckConstraint("ck_loans_due_after_checkout", "due_on > checked_out_on"));
            entity.Property(loan => loan.Id).HasColumnName("id");
            entity.Property(loan => loan.BookId).HasColumnName("book_id");
            entity.Property(loan => loan.ReaderId).HasColumnName("reader_id");
            entity.Property(loan => loan.CheckedOutOn).HasColumnName("checked_out_on").HasColumnType("date");
            entity.Property(loan => loan.DueOn).HasColumnName("due_on").HasColumnType("date");
            entity.Property(loan => loan.ReturnedOn).HasColumnName("returned_on").HasColumnType("date");
            entity.HasIndex(loan => new { loan.BookId, loan.ReturnedOn });
            entity.HasIndex(loan => new { loan.ReaderId, loan.ReturnedOn });
            entity.HasIndex(loan => loan.DueOn);
            entity.HasIndex(loan => new { loan.BookId, loan.ReaderId }).IsUnique().HasFilter("returned_on IS NULL");
            entity.HasOne(loan => loan.Book).WithMany(book => book.Loans)
                .HasForeignKey(loan => loan.BookId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(loan => loan.Reader).WithMany(reader => reader.Loans)
                .HasForeignKey(loan => loan.ReaderId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Reservation>(entity =>
        {
            entity.ToTable("reservations");
            entity.Property(reservation => reservation.Id).HasColumnName("id");
            entity.Property(reservation => reservation.BookId).HasColumnName("book_id");
            entity.Property(reservation => reservation.ReaderId).HasColumnName("reader_id");
            entity.Property(reservation => reservation.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
            entity.Property(reservation => reservation.CancelledAt).HasColumnName("cancelled_at").HasColumnType("timestamp with time zone");
            entity.Property(reservation => reservation.FulfilledAt).HasColumnName("fulfilled_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(reservation => new { reservation.BookId, reservation.CreatedAt });
            entity.HasIndex(reservation => new { reservation.BookId, reservation.ReaderId }).IsUnique()
                .HasFilter("cancelled_at IS NULL AND fulfilled_at IS NULL");
            entity.HasOne(reservation => reservation.Book).WithMany(book => book.Reservations)
                .HasForeignKey(reservation => reservation.BookId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(reservation => reservation.Reader).WithMany(reader => reader.Reservations)
                .HasForeignKey(reservation => reservation.ReaderId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditEntry>(entity =>
        {
            entity.ToTable("audit_entries");
            entity.Property(entry => entry.Id).HasColumnName("id");
            entity.Property(entry => entry.Action).HasColumnName("action").HasMaxLength(80).IsRequired();
            entity.Property(entry => entry.EntityType).HasColumnName("entity_type").HasMaxLength(80).IsRequired();
            entity.Property(entry => entry.EntityId).HasColumnName("entity_id");
            entity.Property(entry => entry.Details).HasColumnName("details").HasMaxLength(1000).IsRequired();
            entity.Property(entry => entry.OccurredAt).HasColumnName("occurred_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(entry => entry.OccurredAt);
        });
    }
}

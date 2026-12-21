using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using LibraryManager.Infrastructure;

namespace LibraryManager.App;

public partial class App : Application
{
    private ServiceProvider? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var connectionString = Environment.GetEnvironmentVariable("LIBRARY_DB_CONNECTION");
        var useSqlite = string.IsNullOrWhiteSpace(connectionString);
        var databasePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LibraryManager", "library.db");

        var services = new ServiceCollection();
        services.AddDbContextFactory<LibraryDbContext>(options =>
        {
            if (useSqlite)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
                options.UseSqlite($"Data Source={databasePath}");
            }
            else
            {
                options.UseNpgsql(connectionString);
            }
        });
        services.AddTransient<LibraryService>();
        services.AddSingleton<MainWindow>();
        _services = services.BuildServiceProvider();

        try
        {
            var factory = _services.GetRequiredService<IDbContextFactory<LibraryDbContext>>();
            using var db = factory.CreateDbContext();
            if (useSqlite)
            {
                db.Database.EnsureCreated();
                SeedDemoData(db);
            }
            else if (!db.Database.CanConnect())
                throw new InvalidOperationException("PostgreSQL недоступен по указанной строке подключения.");

            _services.GetRequiredService<MainWindow>().Show();
        }
        catch (Exception exception)
        {
            var databaseKind = useSqlite ? "локальной базы данных" : "PostgreSQL";
            MessageBox.Show($"Не удалось подключиться к {databaseKind}. Проверьте настройки и доступность базы данных.\n\n{exception.Message}",
                "Ошибка подключения", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    private static void SeedDemoData(LibraryDbContext db)
    {
        if (db.Books.Any() || db.Readers.Any()) return;

        var genre = new LibraryManager.Core.Genre { Name = "Детектив" };
        var author = new LibraryManager.Core.Author { Name = "Анна Примерова" };
        var book = new LibraryManager.Core.Book
        {
            Isbn = "9785000000001",
            Title = "Тайна старого маяка",
            PublishedYear = 2024,
            TotalCopies = 3,
            Genre = genre
        };
        book.BookAuthors.Add(new LibraryManager.Core.BookAuthor { Book = book, Author = author });

        db.Books.Add(book);
        db.Readers.Add(new LibraryManager.Core.Reader
        {
            FirstName = "Иван",
            LastName = "Иванов",
            Email = "ivan@example.local",
            Phone = "+7 900 000-00-00"
        });
        db.SaveChanges();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }
}

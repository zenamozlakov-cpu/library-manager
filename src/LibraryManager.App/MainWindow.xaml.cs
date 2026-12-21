using System.Windows;
using System.Windows.Controls;
using LibraryManager.Core;
using LibraryManager.Infrastructure;

namespace LibraryManager.App;

public partial class MainWindow : Window
{
    private readonly LibraryService _service;
    private CancellationTokenSource? _bookSearchCancellation;
    private CancellationTokenSource? _readerSearchCancellation;

    public MainWindow(LibraryService service)
    {
        InitializeComponent();
        _service = service;
        Loaded += async (_, _) => await ReloadAllAsync();
        Closed += (_, _) =>
        {
            _bookSearchCancellation?.Cancel();
            _readerSearchCancellation?.Cancel();
            _bookSearchCancellation?.Dispose();
            _readerSearchCancellation?.Dispose();
        };
    }

    private async Task<bool> WithServiceAsync(Func<LibraryService, Task> operation, string successMessage, bool showError = true)
    {
        try
        {
            await operation(_service);
            StatusText.Text = $"{successMessage} · {DateTime.Now:HH:mm}";
            return true;
        }
        catch (Exception exception)
        {
            StatusText.Text = "Операция не выполнена";
            if (showError)
                MessageBox.Show(exception.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private async Task ReloadAllAsync()
    {
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var statistics = await _service.GetStatisticsAsync(today);
            BooksCountText.Text = statistics.Books.ToString();
            ReadersCountText.Text = statistics.Readers.ToString();
            LoansCountText.Text = statistics.ActiveLoans.ToString();
            OverdueCountText.Text = statistics.OverdueLoans.ToString();
            BooksGrid.ItemsSource = await _service.SearchBooksAsync(BookSearchBox.Text);
            ReadersGrid.ItemsSource = await _service.SearchReadersAsync(ReaderSearchBox.Text);
            LoansGrid.ItemsSource = await _service.GetLoansAsync(ActiveLoansCheckBox.IsChecked == true);
            OverdueGrid.ItemsSource = await _service.GetDebtorsAsync(today);
            ReservationsGrid.ItemsSource = await _service.GetReservationsAsync();
            PopularGrid.ItemsSource = await _service.GetPopularBooksAsync(DateOnly.MinValue, today, 20);
            HistoryGrid.ItemsSource = await _service.GetHistoryAsync();
            StatusText.Text = $"База данных подключена · обновлено {DateTime.Now:HH:mm}";
        }
        catch (Exception exception)
        {
            StatusText.Text = "Не удалось загрузить данные";
            MessageBox.Show(exception.Message, "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await ReloadAllAsync();

    private async void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != MainTabs || !IsLoaded) return;
        var today = DateOnly.FromDateTime(DateTime.Today);
        switch (MainTabs.SelectedIndex)
        {
            case 2:
                await WithServiceAsync(async service => LoansGrid.ItemsSource = await service.GetLoansAsync(ActiveLoansCheckBox.IsChecked == true), "Выдачи обновлены", false);
                break;
            case 3:
                await WithServiceAsync(async service => OverdueGrid.ItemsSource = await service.GetDebtorsAsync(today), "Список должников обновлён", false);
                break;
            case 4:
                await WithServiceAsync(async service => ReservationsGrid.ItemsSource = await service.GetReservationsAsync(), "Бронирования обновлены", false);
                break;
            case 5:
                await WithServiceAsync(async service => PopularGrid.ItemsSource = await service.GetPopularBooksAsync(DateOnly.MinValue, today, 20), "Рейтинг обновлён", false);
                break;
            case 6:
                await WithServiceAsync(async service => HistoryGrid.ItemsSource = await service.GetHistoryAsync(), "История обновлена", false);
                break;
        }
    }

    private async void BookSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _bookSearchCancellation?.Cancel();
        _bookSearchCancellation?.Dispose();
        var cancellation = _bookSearchCancellation = new CancellationTokenSource();
        var currentQuery = BookSearchBox.Text;
        try
        {
            await Task.Delay(250, cancellation.Token);
            await WithServiceAsync(async service => BooksGrid.ItemsSource = await service.SearchBooksAsync(currentQuery, cancellation.Token), "Список книг обновлён", false);
        }
        catch (OperationCanceledException) { }
    }

    private async void ReaderSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _readerSearchCancellation?.Cancel();
        _readerSearchCancellation?.Dispose();
        var cancellation = _readerSearchCancellation = new CancellationTokenSource();
        var currentQuery = ReaderSearchBox.Text;
        try
        {
            await Task.Delay(250, cancellation.Token);
            await WithServiceAsync(async service => ReadersGrid.ItemsSource = await service.SearchReadersAsync(currentQuery, cancellation.Token), "Список читателей обновлён", false);
        }
        catch (OperationCanceledException) { }
    }

    private async void LoansFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        await WithServiceAsync(async service => LoansGrid.ItemsSource = await service.GetLoansAsync(ActiveLoansCheckBox.IsChecked == true), "Выдачи обновлены", false);
    }

    private async void AddBookButton_Click(object sender, RoutedEventArgs e)
    {
        var data = await GetBookEditorDataAsync(null);
        if (data is null) return;
        if (await WithServiceAsync(service => service.SaveBookAsync(null, data.ToInput()), "Книга добавлена")) await ReloadAllAsync();
    }

    private async void EditBookButton_Click(object sender, RoutedEventArgs e)
    {
        if (BooksGrid.SelectedItem is not BookListItem book) { ShowSelectRowMessage("Выберите книгу для изменения."); return; }
        var data = await GetBookEditorDataAsync(book);
        if (data is null) return;
        if (await WithServiceAsync(service => service.SaveBookAsync(book.Id, data.ToInput()), "Данные книги сохранены")) await ReloadAllAsync();
    }

    private async void DeleteBookButton_Click(object sender, RoutedEventArgs e)
    {
        if (BooksGrid.SelectedItem is not BookListItem book) { ShowSelectRowMessage("Выберите книгу для удаления."); return; }
        if (MessageBox.Show($"Удалить книгу «{book.Title}»?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (await WithServiceAsync(service => service.DeleteBookAsync(book.Id), "Книга удалена")) await ReloadAllAsync();
    }

    private async Task<BookEditData?> GetBookEditorDataAsync(BookListItem? book)
    {
        IReadOnlyList<string> authors = [];
        IReadOnlyList<string> genres = [];
        if (!await WithServiceAsync(async service =>
        {
            authors = await service.GetAuthorsAsync();
            genres = await service.GetGenresAsync();
        }, "Справочники загружены", false)) return null;
        var dialog = new BookEditorDialog(book, authors, genres) { Owner = this };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    private async void AddReaderButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ReaderEditorDialog(null) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (await WithServiceAsync(service => service.SaveReaderAsync(null, dialog.ToInput()), "Читатель добавлен")) await ReloadAllAsync();
    }

    private async void EditReaderButton_Click(object sender, RoutedEventArgs e)
    {
        if (ReadersGrid.SelectedItem is not ReaderListItem reader) { ShowSelectRowMessage("Выберите читателя для изменения."); return; }
        var dialog = new ReaderEditorDialog(reader) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (await WithServiceAsync(service => service.SaveReaderAsync(reader.Id, dialog.ToInput()), "Данные читателя сохранены")) await ReloadAllAsync();
    }

    private async void DeleteReaderButton_Click(object sender, RoutedEventArgs e)
    {
        if (ReadersGrid.SelectedItem is not ReaderListItem reader) { ShowSelectRowMessage("Выберите читателя для удаления."); return; }
        if (MessageBox.Show($"Удалить читателя «{reader.FullName}»?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (await WithServiceAsync(service => service.DeleteReaderAsync(reader.Id), "Читатель удалён")) await ReloadAllAsync();
    }

    private async void BorrowButton_Click(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<BookListItem> books = [];
        IReadOnlyList<ReaderListItem> readers = [];
        if (!await WithServiceAsync(async service =>
        {
            books = await service.SearchBooksAsync(null);
            readers = await service.SearchReadersAsync(null);
        }, "Данные для выдачи загружены", false)) return;
        if (books.Count == 0 || readers.Count == 0) { ShowSelectRowMessage("Для выдачи нужны хотя бы одна книга и один читатель."); return; }
        var availableBooks = books.Where(book => book.AvailableCopies > 0).ToList();
        if (availableBooks.Count == 0) { ShowSelectRowMessage("Сейчас нет доступных экземпляров для выдачи."); return; }
        var dialog = new CheckoutDialog(availableBooks, readers, "Выдать книгу") { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (dialog.DueDate!.Value.Date < DateTime.Today)
        {
            ShowSelectRowMessage("Дата возврата не может быть в прошлом.");
            return;
        }
        if (await WithServiceAsync(service => service.CheckoutBookAsync(dialog.Book!.Id, dialog.Reader!.Id, today, DateOnly.FromDateTime(dialog.DueDate.Value)), "Книга выдана")) await ReloadAllAsync();
    }

    private async void ReturnButton_Click(object sender, RoutedEventArgs e)
    {
        if (LoansGrid.SelectedItem is not LoanListItem loan || loan.ReturnedOn is not null) { ShowSelectRowMessage("Выберите активную выдачу для возврата."); return; }
        var answer = MessageBox.Show($"Принять книгу «{loan.BookTitle}» от читателя {loan.ReaderName}?", "Возврат книги", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        if (await WithServiceAsync(service => service.ReturnBookAsync(loan.Id, DateOnly.FromDateTime(DateTime.Today)), "Книга возвращена")) await ReloadAllAsync();
    }

    private async void ReserveButton_Click(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<BookListItem> books = [];
        IReadOnlyList<ReaderListItem> readers = [];
        if (!await WithServiceAsync(async service =>
        {
            books = await service.SearchBooksAsync(null);
            readers = await service.SearchReadersAsync(null);
        }, "Данные для бронирования загружены", false)) return;
        if (books.Count == 0 || readers.Count == 0) { ShowSelectRowMessage("Для бронирования нужны хотя бы одна книга и один читатель."); return; }
        var unavailableBooks = books.Where(book => book.AvailableCopies == 0).ToList();
        if (unavailableBooks.Count == 0) { ShowSelectRowMessage("Все книги доступны: сначала выдайте книгу, которую хочет получить читатель."); return; }
        var dialog = new CheckoutDialog(unavailableBooks, readers, "Забронировать книгу", includeDueDate: false) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (await WithServiceAsync(service => service.ReserveBookAsync(dialog.Book!.Id, dialog.Reader!.Id), "Бронирование создано")) await ReloadAllAsync();
    }

    private async void CancelReservationButton_Click(object sender, RoutedEventArgs e)
    {
        if (ReservationsGrid.SelectedItem is not ReservationListItem reservation) { ShowSelectRowMessage("Выберите бронирование для отмены."); return; }
        if (MessageBox.Show($"Отменить бронирование книги «{reservation.BookTitle}» читателем {reservation.ReaderName}?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (await WithServiceAsync(service => service.CancelReservationAsync(reservation.Id), "Бронирование отменено")) await ReloadAllAsync();
    }

    private static void ShowSelectRowMessage(string text) => MessageBox.Show(text, "Библиотека", MessageBoxButton.OK, MessageBoxImage.Information);
}

internal sealed record BookEditData(string Title, string ISBN, string Authors, string Genre, int? PublicationYear, int TotalCopies)
{
    public BookInput ToInput() => new(Title, ISBN, Authors, Genre, PublicationYear, TotalCopies);
}

internal sealed class BookEditorDialog : Window
{
    private readonly TextBox _title = new();
    private readonly TextBox _isbn = new();
    private readonly TextBox _year = new();
    private readonly TextBox _copies = new();
    private readonly ComboBox _author = new() { IsEditable = true };
    private readonly ComboBox _genre = new() { IsEditable = true };
    public BookEditData Result { get; private set; } = new("", "", "", "", null, 1);

    public BookEditorDialog(BookListItem? book, IReadOnlyList<string> authors, IReadOnlyList<string> genres)
    {
        Title = book is null ? "Новая книга" : "Изменение книги";
        Width = 480; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize; Background = System.Windows.Media.Brushes.White;
        _title.Text = book?.Title ?? ""; _isbn.Text = book?.Isbn ?? ""; _year.Text = book?.PublishedYear?.ToString() ?? ""; _copies.Text = book?.TotalCopies.ToString() ?? "1";
        _author.ItemsSource = authors; _author.Text = book?.Authors ?? "";
        _genre.ItemsSource = genres; _genre.Text = book?.Genre ?? "";
        var panel = new StackPanel { Margin = new Thickness(24) };
        DialogFields.AddField(panel, "Название", _title); DialogFields.AddField(panel, "Автор(ы), через запятую", _author); DialogFields.AddField(panel, "Жанр", _genre);
        DialogFields.AddField(panel, "ISBN", _isbn); DialogFields.AddField(panel, "Год издания", _year); DialogFields.AddField(panel, "Количество экземпляров", _copies);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(new Button { Content = "Отмена", IsCancel = true });
        var save = new Button { Content = "Сохранить", IsDefault = true, Background = System.Windows.Media.Brushes.SteelBlue, Foreground = System.Windows.Media.Brushes.White };
        save.Click += (_, _) =>
        {
            if (!int.TryParse(_copies.Text, out var copies)) { MessageBox.Show("Укажите целое количество экземпляров.", Title, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            int? year = null;
            if (!string.IsNullOrWhiteSpace(_year.Text))
            {
                if (!int.TryParse(_year.Text, out var parsed)) { MessageBox.Show("Укажите год числом.", Title, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
                year = parsed;
            }
            Result = new BookEditData(_title.Text, _isbn.Text, _author.Text, _genre.Text, year, copies);
            DialogResult = true;
        };
        buttons.Children.Add(save); panel.Children.Add(buttons); Content = panel;
    }
}

internal sealed class ReaderEditorDialog : Window
{
    private readonly TextBox _firstName = new();
    private readonly TextBox _lastName = new();
    private readonly TextBox _email = new();
    private readonly TextBox _phone = new();

    public ReaderEditorDialog(ReaderListItem? reader)
    {
        Title = reader is null ? "Новый читатель" : "Изменение читателя";
        Width = 460; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize; Background = System.Windows.Media.Brushes.White;
        _firstName.Text = reader?.FirstName ?? ""; _lastName.Text = reader?.LastName ?? "";
        _email.Text = reader?.Email ?? ""; _phone.Text = reader?.Phone ?? "";
        var panel = new StackPanel { Margin = new Thickness(24) };
        DialogFields.AddField(panel, "Имя", _firstName); DialogFields.AddField(panel, "Фамилия", _lastName);
        DialogFields.AddField(panel, "Электронная почта", _email); DialogFields.AddField(panel, "Телефон", _phone);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(new Button { Content = "Отмена", IsCancel = true });
        var save = new Button { Content = "Сохранить", IsDefault = true, Background = System.Windows.Media.Brushes.SteelBlue, Foreground = System.Windows.Media.Brushes.White };
        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_firstName.Text) || string.IsNullOrWhiteSpace(_lastName.Text))
            { MessageBox.Show("Введите имя и фамилию читателя.", Title, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            DialogResult = true;
        };
        buttons.Children.Add(save); panel.Children.Add(buttons); Content = panel;
    }

    public ReaderInput ToInput() => new(_firstName.Text, _lastName.Text, _email.Text, _phone.Text);
}

internal sealed class CheckoutDialog : Window
{
    private readonly ComboBox _books = new() { DisplayMemberPath = nameof(BookListItem.Title) };
    private readonly ComboBox _readers = new() { DisplayMemberPath = nameof(ReaderListItem.FullName) };
    private readonly DatePicker _dueDate = new() { SelectedDate = DateTime.Today.AddDays(14), Margin = new Thickness(4, 5, 4, 5), DisplayDateStart = DateTime.Today.AddDays(1) };
    public BookListItem? Book => _books.SelectedItem as BookListItem;
    public ReaderListItem? Reader => _readers.SelectedItem as ReaderListItem;
    public DateTime? DueDate => _dueDate.SelectedDate;

    public CheckoutDialog(IReadOnlyList<BookListItem> books, IReadOnlyList<ReaderListItem> readers, string title, bool includeDueDate = true)
    {
        Title = title; Width = 480; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize; Background = System.Windows.Media.Brushes.White;
        _books.ItemsSource = books; _books.SelectedIndex = 0;
        _readers.ItemsSource = readers; _readers.SelectedIndex = 0;
        var panel = new StackPanel { Margin = new Thickness(24) };
        DialogFields.AddField(panel, "Книга", _books); DialogFields.AddField(panel, "Читатель", _readers);
        if (includeDueDate) DialogFields.AddField(panel, "Вернуть до", _dueDate);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(new Button { Content = "Отмена", IsCancel = true });
        var submit = new Button { Content = "Подтвердить", IsDefault = true, Background = System.Windows.Media.Brushes.SteelBlue, Foreground = System.Windows.Media.Brushes.White };
        submit.Click += (_, _) =>
        {
            if (Book is null || Reader is null || (includeDueDate && DueDate is null))
            { MessageBox.Show("Выберите книгу и читателя.", Title, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            DialogResult = true;
        };
        buttons.Children.Add(submit); panel.Children.Add(buttons); Content = panel;
    }
}

internal static class DialogFields
{
    public static void AddField(Panel panel, string label, Control control)
    {
        panel.Children.Add(new TextBlock
        {
            Text = label,
            Margin = new Thickness(4, 7, 4, 0),
            Foreground = System.Windows.Media.Brushes.DimGray
        });
        panel.Children.Add(control);
    }
}

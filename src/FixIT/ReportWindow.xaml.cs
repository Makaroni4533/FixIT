using System.Globalization;
using System.Windows;
using FixIT.Data;
using Microsoft.Data.SqlClient;

namespace FixIT;

public partial class ReportWindow : Window
{
    private readonly DatabaseService _database;
    private bool _loading;
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    internal ReportWindow(DatabaseService database)
    {
        InitializeComponent();
        _database = database;
        SetCurrentMonth();
    }

    // Период по умолчанию начинается первого числа текущего месяца и заканчивается сегодня.
    private void SetCurrentMonth()
    {
        DateTime today = DateTime.Today;
        FromInput.Text = new DateTime(today.Year,today.Month,1).ToString("dd.MM.yyyy",Russian);
        ThroughInput.Text = today.ToString("dd.MM.yyyy",Russian);
    }

    private async void WindowLoaded(object sender, RoutedEventArgs e) => await LoadReportAsync();
    private async void Generate(object sender, RoutedEventArgs e) => await LoadReportAsync();

    private async void CurrentMonth(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SetCurrentMonth();
        await LoadReportAsync();
    }

    private async Task LoadReportAsync()
    {
        if (_loading) return;
        _loading = true;
        PeriodControls.IsEnabled = false;
        // Убираем предыдущие результаты, чтобы их не приняли за отчёт по новому периоду при ошибке загрузки.
        CompletedText.Text = "—";
        RevenueText.Text = "—";
        ServicesGrid.ItemsSource = null;
        EmptyText.Visibility = Visibility.Collapsed;
        ReportMessage.Text = "Формирование отчёта…";

        try
        {
            // Явные форматы дат исключают путаницу между днём и месяцем в настройках разных компьютеров.
            string[] formats = ["d.M.yyyy","dd.MM.yyyy"];
            if (!DateTime.TryParseExact(FromInput.Text.Trim(),formats,Russian,DateTimeStyles.None,out DateTime from) ||
                !DateTime.TryParseExact(ThroughInput.Text.Trim(),formats,Russian,DateTimeStyles.None,out DateTime through))
                throw new InputException("Введите обе даты в формате дд.мм.гггг, например 24.11.2026.");

            var report = await _database.ReadReportAsync(from,through);
            CompletedText.Text = report.Completed.ToString("N0",Russian);
            RevenueText.Text = report.Revenue.ToString("N2",Russian);
            ServicesGrid.ItemsSource = report.Services;
            EmptyText.Visibility = report.Services.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ReportMessage.Text = report.Completed == 0
                ? $"За период {from:dd.MM.yyyy} — {through:dd.MM.yyyy} закрытых заявок нет."
                : $"Отчёт за {from:dd.MM.yyyy} — {through:dd.MM.yyyy}.";
        }
        catch (InputException error) { ReportMessage.Text = error.Message; }
        catch (SqlException)
        {
            ReportMessage.Text = "Не удалось сформировать отчёт. Проверьте подключение к SQL Server и повторите попытку.";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            ReportMessage.Text = "Проверьте настройки строки подключения FIXIT_CONNECTION_STRING.";
        }
        finally
        {
            PeriodControls.IsEnabled = true;
            _loading = false;
        }
    }
}

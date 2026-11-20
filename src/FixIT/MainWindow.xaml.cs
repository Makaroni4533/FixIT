using System.Windows;
using FixIT.Data;
using Microsoft.Data.SqlClient;

namespace FixIT;

public partial class MainWindow : Window
{
    private readonly DatabaseService _database = new();
    private bool _loading;

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void WindowLoaded(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void CheckConnection(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        // Защита от повторных запросов, пока предыдущая загрузка ещё выполняется.
        if (_loading)
            return;

        _loading = true;
        CheckButton.IsEnabled = false;
        SummaryList.ItemsSource = null;
        ConnectionMessage.Text = "Подключение к SQL Server…";

        try
        {
            SummaryList.ItemsSource = await _database.ReadSummaryAsync();
            ConnectionMessage.Text = "Подключение установлено. Сведения о базе обновлены.";
        }
        catch (SqlException)
        {
            ConnectionMessage.Text = "Подключение не удалось. Проверьте экземпляр SQL Server и выполните database/schema.sql.";
        }
        catch (ArgumentException)
        {
            ConnectionMessage.Text = "Проверьте формат строки подключения в FIXIT_CONNECTION_STRING.";
        }
        catch (InvalidOperationException)
        {
            ConnectionMessage.Text = "Не удалось открыть подключение. Проверьте настройки и повторите попытку.";
        }
        finally
        {
            CheckButton.IsEnabled = true;
            _loading = false;
        }
    }
}

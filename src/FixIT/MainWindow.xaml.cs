using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FixIT.Data;
using Microsoft.Data.SqlClient;

namespace FixIT;

public partial class MainWindow : Window
{
    private readonly DatabaseService _database = new();
    private bool _loading;

    public IReadOnlyList<StatusChoice> StatusChoices { get; } =
    [
        new(0, "Новая"), new(1, "В работе"), new(2, "Закрыта")
    ];

    public MainWindow()
    {
        InitializeComponent();
        StatusInput.ItemsSource = new StatusChoice[]
        {
            new(null, "Все статусы"), new(0, "Новая"), new(1, "В работе"), new(2, "Закрыта")
        };
        StatusInput.SelectedIndex = 0;
    }

    private async void WindowLoaded(object sender, RoutedEventArgs e) => await RunAsync(() => RefreshAsync());
    private async void CheckConnection(object sender, RoutedEventArgs e) => await RunAsync(() => RefreshAsync());

    // События при начальной настройке и текущей загрузке пропускаем, чтобы не запускать повторные запросы.
    private async void FiltersChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _loading) return;
        await RunAsync(async () =>
        {
            if (ReferenceEquals(sender, ArchiveInput))
            {
                StatusInput.SelectedIndex = 0;
                StatusInput.IsEnabled = true;
            }
            await RefreshAsync();
        });
    }

    private async void RepairStatusChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox combo || combo.DataContext is not Repair repair ||
            combo.SelectedItem is not StatusChoice { Value: byte status } || status == repair.Status)
            return;

        e.Handled = true;
        if (!_loading)
        {
            await RunAsync(async () =>
            {
                await _database.ChangeRepairStatusAsync(repair, status);
                await RefreshAfterSaveAsync($"Статус заявки № {repair.Id} изменён.");
            });
        }
        // При отказе бизнес-правила возвращаем в списке фактический сохранённый статус.
        combo.GetBindingExpression(ComboBox.SelectedValueProperty)?.UpdateTarget();
    }

    private async void SearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await RunAsync(() => RefreshAsync());
        }
    }

    private void OpenReport(object sender, RoutedEventArgs e)
    {
        var report = new ReportWindow(_database) { Owner = this };
        report.ShowDialog();
    }

    private async void OpenCustomers(object sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            var window = new CustomersWindow(_database) { Owner = this };
            window.ShowDialog();
            if (window.HasChanges)
                await RefreshAfterSaveAsync("Клиенты и устройства обновлены.");
        });
    }

    private async void NewRepair(object sender, RoutedEventArgs e) => await RunAsync(() => ShowRepairAsync(null));

    private async void OpenRepair(object sender, RoutedEventArgs e)
    {
        if (RepairsGrid.SelectedItems.Count == 1 && RepairsGrid.SelectedItem is Repair repair)
            await RunAsync(() => ShowRepairAsync(repair));
    }

    private async void ArchiveRepair(object sender, RoutedEventArgs e)
    {
        var repairs = RepairsGrid.SelectedItems.Cast<Repair>().ToList();
        if (repairs.Count == 0) return;
        bool archive = !repairs[0].Archived;
        await RunAsync(async () =>
        {
            await _database.SetArchivedAsync(repairs, archive);
            string message = archive ? $"Перемещено в архив: {repairs.Count}."
                : $"Возвращено из архива: {repairs.Count}.";
            await RefreshAfterSaveAsync(message);
        });
    }

    private async Task ShowRepairAsync(Repair? repair)
    {
        var devices = await _database.ReadDevicesAsync();
        if (devices.Count == 0)
            throw new InputException("Сначала добавьте клиента и его устройство через «Клиенты и устройства».");
        var technicians = await _database.ReadTechniciansAsync();
        IReadOnlyList<StatusEntry> history = repair is null ? [] : await _database.ReadHistoryAsync(repair.Id);
        var window = new RepairWindow(_database, devices, technicians, history, repair) { Owner = this };
        window.ShowDialog();
        if (window.HasChanges)
        {
            SearchInput.Clear();
            StatusInput.SelectedIndex = 0;
            if (repair is null) ArchiveInput.SelectedIndex = 0;
            StatusInput.IsEnabled = true;
            await RefreshAfterSaveAsync(window.SavedId is int id ? $"Заявка № {id} сохранена." : "Список мастеров обновлён.");
        }
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateActions();

    private void UpdateActions()
    {
        int count = RepairsGrid.SelectedItems.Count;
        var repair = RepairsGrid.SelectedItem as Repair;
        OpenButton.IsEnabled = !_loading && count == 1;
        ArchiveButton.IsEnabled = !_loading && count > 0;
        string action = repair?.Archived == true ? "Вернуть из архива" : "В архив";
        ArchiveButton.Content = count > 1 ? $"{action} ({count})" : action;
    }

    // Если сохранение уже выполнено, ошибка обновления списка не должна скрывать сообщение об успехе.
    private async Task RefreshAfterSaveAsync(string message)
    {
        try { await RefreshAsync(); ConnectionMessage.Text = message; }
        catch (SqlException)
        {
            ConnectionMessage.Text = $"{message} Обновить список не удалось. Нажмите «Обновить» после восстановления подключения.";
        }
    }

    private async Task RefreshAsync()
    {
        ConnectionMessage.Text = "Загрузка…";
        var repairs = await _database.ReadRepairsAsync(SearchInput.Text,
            (StatusInput.SelectedItem as StatusChoice)?.Value, ArchiveInput.SelectedIndex == 1);
        RepairsGrid.ItemsSource = repairs;
        EmptyPanel.Visibility = repairs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ConnectionMessage.Text = $"Подключение установлено · Найдено заявок: {repairs.Count}";
    }

    // Пока выполняется запрос, блокируем повторные действия; finally восстанавливает доступ и при ошибке.
    private async Task RunAsync(Func<Task> operation)
    {
        if (_loading) return;
        _loading = true;
        MainCommands.IsEnabled = false;
        RecordCommands.IsEnabled = false;
        RepairsGrid.IsEnabled = false;
        Filters.IsEnabled = false;
        try { await operation(); }
        catch (InputException error) { ConnectionMessage.Text = error.Message; }
        catch (SqlException)
        {
            ConnectionMessage.Text = "Не удалось выполнить операцию. Проверьте подключение к SQL Server и обновите список.";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            ConnectionMessage.Text = "Проверьте настройки FIXIT_CONNECTION_STRING и повторите попытку.";
        }
        finally
        {
            MainCommands.IsEnabled = true;
            RecordCommands.IsEnabled = true;
            RepairsGrid.IsEnabled = true;
            Filters.IsEnabled = true;
            _loading = false;
            UpdateActions();
        }
    }
}

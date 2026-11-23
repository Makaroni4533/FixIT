using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using FixIT.Data;
using Microsoft.Data.SqlClient;

namespace FixIT;

public partial class CustomersWindow : Window
{
    private readonly DatabaseService _database;
    private bool _busy;
    internal bool HasChanges { get; private set; }

    internal CustomersWindow(DatabaseService database)
    {
        InitializeComponent();
        _database = database;
    }

    private async void WindowLoaded(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void Reload(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void TabChanged(object sender, SelectionChangedEventArgs e)
    {
        // Игнорируем события выбора строк и владельца, всплывающие от дочерних элементов.
        if (IsLoaded && !_busy && ReferenceEquals(e.Source, Forms))
            await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        await RunAsync(async () =>
        {
            await LoadListsAsync();
            StatusMessage.Text = "Списки обновлены.";
        });
    }

    private async Task LoadListsAsync(int? customerId = null, int? deviceId = null)
    {
        // Получаем оба списка до изменения интерфейса, чтобы при сбое сохранить прежний выбор.
        var customers = await _database.ReadCustomersAsync();
        var devices = await _database.ReadDevicesAsync();
        // После добавления клиента выбираем его владельцем нового устройства, иначе сохраняем прежний выбор.
        int? selectedOwner = customerId ?? OwnerInput.SelectedValue as int?;

        CustomersGrid.ItemsSource = customers;
        DevicesGrid.ItemsSource = devices;
        OwnerInput.ItemsSource = customers;
        OwnerInput.SelectedValue = selectedOwner;
        NoCustomers.Visibility = customers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoDevices.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        OwnerHint.Visibility = customers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AddDeviceButton.IsEnabled = customers.Count > 0;

        if (customerId.HasValue)
        {
            CustomersGrid.SelectedItem = customers.FirstOrDefault(customer => customer.Id == customerId);
            CustomersGrid.ScrollIntoView(CustomersGrid.SelectedItem);
        }
        if (deviceId.HasValue)
        {
            DevicesGrid.SelectedItem = devices.FirstOrDefault(device => device.Id == deviceId);
            DevicesGrid.ScrollIntoView(DevicesGrid.SelectedItem);
        }
    }

    private async void AddCustomer(object sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            int id = await _database.AddCustomerAsync(FullNameInput.Text, PhoneInput.Text);
            HasChanges = true;
            // Сбрасываем уже сохранённые поля, даже если последующее обновление списка завершится ошибкой.
            FullNameInput.Clear();
            PhoneInput.Clear();
            await RefreshAfterSaveAsync($"Клиент № {id} добавлен. На вкладке «Устройства» можно зарегистрировать его устройство.",
                customerId: id);
        });
    }

    private async void AddDevice(object sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            if (OwnerInput.SelectedValue is not int ownerId)
                throw new InputException("Выберите владельца устройства.");
            int id = await _database.AddDeviceAsync(ownerId, ModelInput.Text, SerialInput.Text);
            HasChanges = true;
            ModelInput.Clear();
            SerialInput.Clear();
            await RefreshAfterSaveAsync($"Устройство № {id} добавлено.", deviceId: id);
        });
    }

    private async void DeleteRecord(object sender, RoutedEventArgs e)
    {
        bool customerTab = CustomerTab.IsSelected;
        int id;
        string label;
        if (customerTab && CustomersGrid.SelectedItem is Customer customer)
        {
            id = customer.Id;
            label = $"клиента «{customer.FullName}»";
        }
        else if (!customerTab && DevicesGrid.SelectedItem is Device device)
        {
            id = device.Id;
            label = $"устройство «{device.Model}»";
        }
        else
        {
            StatusMessage.Text = "Выберите запись в таблице для удаления.";
            return;
        }
        if (MessageBox.Show(this, $"Удалить {label}? Восстановить запись будет невозможно.", "Удаление записи",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunAsync(async () =>
        {
            if (customerTab) await _database.DeleteCustomerAsync(id);
            else await _database.DeleteDeviceAsync(id);
            HasChanges = true;
            await RefreshAfterSaveAsync("Запись удалена.");
        }, customerTab ? "У клиента есть устройства. Сначала удалите связанные устройства."
            : "У устройства есть заявки, включая архивные. Сначала удалите связанные заявки.");
    }

    private async Task RefreshAfterSaveAsync(string result, int? customerId = null, int? deviceId = null)
    {
        try
        {
            await LoadListsAsync(customerId, deviceId);
            StatusMessage.Text = result;
        }
        catch (Exception error) when (error is SqlException or ArgumentException or InvalidOperationException)
        {
            StatusMessage.Text = $"{result} Списки обновить не удалось. Нажмите «Обновить списки» после восстановления подключения.";
        }
    }

    private async Task RunAsync(Func<Task> operation, string? foreignKeyMessage = null)
    {
        // Блокируем повторное сохранение и закрытие окна до ответа SQL Server.
        if (_busy)
            return;
        _busy = true;
        Forms.IsEnabled = false;
        ReloadButton.IsEnabled = false;
        DeleteRecordButton.IsEnabled = false;
        StatusMessage.Text = "Выполняется…";

        try
        {
            await operation();
        }
        catch (InputException error)
        {
            StatusMessage.Text = error.Message;
        }
        // Нарушение уникального индекса означает, что такой серийный номер уже зарегистрирован.
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            StatusMessage.Text = "Устройство с таким серийным номером уже существует.";
        }
        // Внешние ключи не позволяют удалить запись, от которой зависят другие данные.
        catch (SqlException error) when (error.Number == 547)
        {
            StatusMessage.Text = foreignKeyMessage ??
                "Выбранный клиент больше недоступен. Обновите списки и выберите владельца.";
        }
        catch (SqlException)
        {
            StatusMessage.Text = "Не удалось выполнить операцию. Проверьте подключение к SQL Server.";
        }
        catch (ArgumentException)
        {
            StatusMessage.Text = "Проверьте формат строки подключения FIXIT_CONNECTION_STRING.";
        }
        catch (InvalidOperationException)
        {
            StatusMessage.Text = "Не удалось открыть подключение к базе. Проверьте настройки и повторите попытку.";
        }
        finally
        {
            Forms.IsEnabled = true;
            ReloadButton.IsEnabled = true;
            DeleteRecordButton.IsEnabled = true;
            _busy = false;
        }
    }

    private void WindowClosing(object? sender, CancelEventArgs e) => e.Cancel = _busy;
}

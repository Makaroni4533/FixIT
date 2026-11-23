using System.ComponentModel;
using System.Globalization;
using System.Windows;
using FixIT.Data;
using Microsoft.Data.SqlClient;

namespace FixIT;

public partial class RepairWindow : Window
{
    private readonly DatabaseService _database;
    private readonly Repair? _original;
    private bool _busy;
    internal bool HasChanges { get; private set; }
    internal int? SavedId { get; private set; }

    internal RepairWindow(DatabaseService database, IReadOnlyList<Device> devices,
        IReadOnlyList<Technician> technicians, IReadOnlyList<StatusEntry> history, Repair? original)
    {
        InitializeComponent();
        _database = database;
        _original = original;
        DeviceInput.ItemsSource = devices.Select(device => new DeviceChoice(device.Id,
            $"{device.Name} — {device.Owner}")).ToList();
        SetTechnicians(technicians, original?.TechnicianId);
        byte current = original?.Status ?? 0;
        StateInput.ItemsSource = Enumerable.Range(current, 3 - current)
            .Select(status => new StatusChoice((byte)status, RepairStates.Label((byte)status))).ToList();
        StateInput.SelectedIndex = 0;

        if (original is null) return;
        Title = $"Заявка № {original.Id}";
        Heading.Text = Title;
        DeviceInput.SelectedValue = original.DeviceId;
        ProblemInput.Text = original.Problem;
        DiagnosisInput.Text = original.Diagnosis ?? "";
        AmountInput.Text = original.Total.ToString("0.00", CultureInfo.GetCultureInfo("ru-RU"));
        HistoryGrid.ItemsSource = history;
        HistorySection.Visibility = Visibility.Visible;
        if (original.Status == 2 || original.Archived)
        {
            Fields.IsEnabled = false;
            SaveButton.Visibility = Visibility.Collapsed;
            Message.Text = original.Archived ? "Заявка в архиве. Для редактирования верните её в реестр."
                : "Ремонт закрыт. Доступен просмотр карточки и истории.";
        }
    }

    private void SetTechnicians(IReadOnlyList<Technician> technicians, int? selectedId)
    {
        var choices = new List<TechnicianChoice> { new(null, "Не назначен") };
        choices.AddRange(technicians.Select(tech => new TechnicianChoice(tech.Id, tech.FullName)));
        TechnicianInput.ItemsSource = choices;
        TechnicianInput.SelectedItem = choices.FirstOrDefault(choice => choice.Id == selectedId) ?? choices[0];
    }

    private async void SaveRepair(object sender, RoutedEventArgs e)
    {
        if (_busy || _original?.Status == 2 || _original?.Archived == true) return;
        SetBusy(true);
        try
        {
            if (DeviceInput.SelectedValue is not int deviceId)
                throw new InputException("Выберите устройство и клиента.");
            var input = new RepairInput(deviceId, (TechnicianInput.SelectedItem as TechnicianChoice)?.Id,
                ProblemInput.Text, DiagnosisInput.Text, (StateInput.SelectedItem as StatusChoice)?.Value ?? 0);
            // Принимаем запятую и точку как разделитель дробной части стоимости.
            string amountText = AmountInput.Text.Trim().Replace(',', '.');
            if (!decimal.TryParse(amountText, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out decimal amount))
                throw new InputException("Введите сумму числом, например 2500,50.");
            SavedId = await _database.SaveRepairAsync(_original, input, amount);
            HasChanges = true;
        }
        catch (InputException error) { Message.Text = error.Message; }
        catch (SqlException error) when (error.Number == 547)
        {
            Message.Text = "Устройство или мастер больше недоступны. Закройте карточку и обновите список.";
        }
        catch (SqlException)
        {
            Message.Text = "Не удалось сохранить заявку. Проверьте подключение и повторите попытку.";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            Message.Text = "Проверьте настройки подключения и повторите попытку.";
        }
        finally { SetBusy(false); }
        if (SavedId.HasValue) DialogResult = true;
    }

    private async void AddTechnician(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        SetBusy(true);
        try
        {
            int id = await _database.AddTechnicianAsync(MasterName.Text);
            HasChanges = true;
            MasterName.Clear();
            Message.Text = "Мастер добавлен.";
            try
            {
                // После обновления списка сразу назначаем заявке только что добавленного мастера.
                SetTechnicians(await _database.ReadTechniciansAsync(), id);
                MasterForm.IsExpanded = false;
            }
            catch (SqlException)
            {
                Message.Text += " Список обновить не удалось. Откройте карточку заново.";
            }
        }
        catch (InputException error) { Message.Text = error.Message; }
        catch (SqlException) { Message.Text = "Не удалось добавить мастера. Проверьте подключение к базе."; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            Message.Text = "Проверьте настройки подключения.";
        }
        finally { SetBusy(false); }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        Fields.IsEnabled = !busy;
        SaveButton.IsEnabled = !busy;
        CancelButton.IsEnabled = !busy;
        if (busy) Message.Text = "Сохранение…";
    }

    // Не даём закрыть карточку, пока выполняется сохранение и результат операции ещё неизвестен.
    private void WindowClosing(object? sender, CancelEventArgs e) => e.Cancel = _busy;
    private sealed record DeviceChoice(int Id, string Label);
    private sealed record TechnicianChoice(int? Id, string Name);
}

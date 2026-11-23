using System.Data;
using Microsoft.Data.SqlClient;

namespace FixIT.Data;

// Работа с SQL Server вынесена из обработчиков окна.
internal sealed partial class DatabaseService(string? connectionString = null)
{
    private const string DefaultConnection =
        @"Server=(localdb)\MSSQLLocalDB;Database=FixIT_2026;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=5";

    // Строка из переменной окружения позволяет подключить другую базу без изменения исходников.
    private async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(connectionString ??
            Environment.GetEnvironmentVariable("FIXIT_CONNECTION_STRING") ?? DefaultConnection);
        try
        {
            await connection.OpenAsync();
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<IReadOnlyList<DatabaseSummary>> ReadSummaryAsync()
    {
        await using var connection = await OpenAsync();
        // Одна выборка возвращает актуальное число записей в основных справочниках.
        await using var command = new SqlCommand("""
            SELECT N'Клиенты', COUNT(*) FROM dbo.Customers
            UNION ALL SELECT N'Устройства', COUNT(*) FROM dbo.Devices
            UNION ALL SELECT N'Заявки', COUNT(*) FROM dbo.Requests
            UNION ALL SELECT N'Мастера', COUNT(*) FROM dbo.Technicians
            UNION ALL SELECT N'Услуги', COUNT(*) FROM dbo.Services;
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var summary = new List<DatabaseSummary>();
        while (await reader.ReadAsync())
            summary.Add(new DatabaseSummary(reader.GetString(0), reader.GetInt32(1)));
        return summary;
    }

    public async Task<IReadOnlyList<Customer>> ReadCustomersAsync()
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand(
            "SELECT CustomerId, FullName, Phone FROM dbo.Customers ORDER BY FullName, CustomerId", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var customers = new List<Customer>();
        while (await reader.ReadAsync())
            customers.Add(new Customer(reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
        return customers;
    }

    // Название для выбора заявки берём из поля «Устройство» клиента; при пустом значении используем модель.
    public async Task<IReadOnlyList<Device>> ReadDevicesAsync()
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            SELECT d.DeviceId, d.CustomerId, c.FullName, d.Model, d.SerialNumber, COALESCE(NULLIF(LTRIM(RTRIM(c.Phone)), N''), d.Model)
            FROM dbo.Devices d
            JOIN dbo.Customers c ON c.CustomerId = d.CustomerId
            ORDER BY d.DeviceId DESC
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var devices = new List<Device>();
        while (await reader.ReadAsync())
            devices.Add(new Device(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2),
                reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5)));
        return devices;
    }

    public async Task<int> AddCustomerAsync(string fullName, string phone)
    {
        fullName = InputRules.Required(fullName, "ФИО", 150);
        phone = InputRules.Required(phone, "Устройство", 30);
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            INSERT dbo.Customers (FullName, Phone)
            OUTPUT inserted.CustomerId VALUES (@name, @phone)
            """, connection);
        command.Parameters.Add("@name", SqlDbType.NVarChar, 150).Value = fullName;
        command.Parameters.Add("@phone", SqlDbType.NVarChar, 30).Value = phone;
        return (int)(await command.ExecuteScalarAsync())!;
    }

    public async Task<int> AddDeviceAsync(int customerId, string model, string serialNumber)
    {
        if (customerId <= 0)
            throw new InputException("Выберите владельца устройства.");
        model = InputRules.Required(model, "Модель", 150);
        string? serial = InputRules.Optional(serialNumber, "Серийный номер", 100);
        await using var connection = await OpenAsync();
        // Внешний ключ проверяет владельца, уникальный индекс — заполненный серийный номер.
        await using var command = new SqlCommand("""
            INSERT dbo.Devices (CustomerId, Model, SerialNumber)
            OUTPUT inserted.DeviceId VALUES (@customer, @model, @serial)
            """, connection);
        command.Parameters.Add("@customer", SqlDbType.Int).Value = customerId;
        command.Parameters.Add("@model", SqlDbType.NVarChar, 150).Value = model;
        command.Parameters.Add("@serial", SqlDbType.NVarChar, 100).Value = (object?)serial ?? DBNull.Value;
        return (int)(await command.ExecuteScalarAsync())!;
    }
}

internal sealed record DatabaseSummary(string Name, int Count);

internal sealed record Customer(int Id, string FullName, string Phone)
{
    public string Label => $"{FullName} · {Phone}";
}

internal sealed record Device(int Id, int CustomerId, string Owner, string Model, string? SerialNumber, string Name);

internal sealed class InputException(string message) : Exception(message);

internal static class InputRules
{
    public static string Required(string value, string field, int maxLength) =>
        Optional(value, field, maxLength) ?? throw new InputException($"Заполните поле «{field}».");

    public static string? Optional(string value, string field, int maxLength)
    {
        string trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new InputException($"Поле «{field}» должно содержать до {maxLength} символов.");
        return trimmed.Length == 0 ? null : trimmed;
    }
}

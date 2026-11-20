using Microsoft.Data.SqlClient;

namespace FixIT.Data;

// Работа с SQL Server вынесена из обработчиков окна.
internal sealed class DatabaseService
{
    private const string DefaultConnection =
        @"Server=(localdb)\MSSQLLocalDB;Database=FixIT_2026;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=5";

    public async Task<IReadOnlyList<DatabaseSummary>> ReadSummaryAsync()
    {
        string connectionString = Environment.GetEnvironmentVariable("FIXIT_CONNECTION_STRING") ?? DefaultConnection;
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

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
}

internal sealed record DatabaseSummary(string Name, int Count);

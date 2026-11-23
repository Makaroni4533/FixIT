using System.Data;
using Microsoft.Data.SqlClient;

namespace FixIT.Data;

internal sealed partial class DatabaseService
{
    public async Task<RepairReport> ReadReportAsync(DateTime from, DateTime through)
    {
        from = from.Date;
        through = through.Date;
        if (through < from)
            throw new InputException("Дата окончания должна быть не раньше даты начала.");

        // Верхняя граница исключающая, поэтому выбранный последний день учитывается целиком.
        DateTime? until = through == DateTime.MaxValue.Date ? null : through.AddDays(1);
        await using var connection = await OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            // Блокировки удерживают согласованное состояние заявок и услуг для обоих результатов.
            // Признак архива не ограничивает выборку завершённых ремонтов.
            await using var command = new SqlCommand("""
                SELECT r.RequestId, r.Total INTO #Completed
                FROM dbo.Requests r
                WHERE r.Status=2 AND r.ClosedAt>=@from
                  AND (@until IS NULL OR r.ClosedAt<@until);

                SELECT COUNT(*) AS Completed, COALESCE(SUM(Total),0) AS Revenue FROM #Completed;

                SELECT s.Name, SUM(CONVERT(bigint,rs.Quantity)) AS Quantity,
                       SUM(rs.Quantity*rs.UnitPrice) AS Revenue
                FROM #Completed r
                JOIN dbo.RequestServices rs ON rs.RequestId=r.RequestId
                JOIN dbo.Services s ON s.ServiceId=rs.ServiceId
                GROUP BY s.ServiceId,s.Name
                ORDER BY Revenue DESC,s.Name;
                """, connection, transaction);
            command.Parameters.Add("@from", SqlDbType.DateTime2).Value = from;
            command.Parameters.Add("@until", SqlDbType.DateTime2).Value = (object?)until ?? DBNull.Value;

            // Первый результат содержит итоги по заявкам, второй — детализацию услуг без повторного подсчёта заявок.
            int completed;
            decimal revenue;
            var services = new List<ServiceRevenue>();
            await using (var reader = await command.ExecuteReaderAsync())
            {
                await reader.ReadAsync();
                completed = reader.GetInt32(0);
                revenue = reader.GetDecimal(1);
                // Переходим ко второму SELECT того же запроса: количеству и выручке по услугам.
                await reader.NextResultAsync();
                while (await reader.ReadAsync())
                    services.Add(new ServiceRevenue(reader.GetString(0), reader.GetInt64(1), reader.GetDecimal(2)));
            }
            await transaction.CommitAsync();
            return new RepairReport(completed, revenue, services);
        }
        catch
        {
            if (transaction.Connection is not null)
                await transaction.RollbackAsync();
            throw;
        }
    }
}

internal sealed record ServiceRevenue(string Name, long Quantity, decimal Revenue);
internal sealed record RepairReport(int Completed, decimal Revenue, IReadOnlyList<ServiceRevenue> Services);

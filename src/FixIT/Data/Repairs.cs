using System.Data;
using Microsoft.Data.SqlClient;

namespace FixIT.Data;

internal sealed partial class DatabaseService
{
    public async Task<IReadOnlyList<Repair>> ReadRepairsAsync(string search, byte? status, bool archived = false)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            SELECT r.RequestId, r.DeviceId, COALESCE(NULLIF(LTRIM(RTRIM(c.Phone)), N''), d.Model), c.FullName, r.TechnicianId, t.FullName,
                   r.Problem, r.Diagnosis, r.Status, r.CreatedAt, r.Total, r.Version, r.IsArchived
            FROM dbo.Requests r
            JOIN dbo.Devices d ON d.DeviceId = r.DeviceId
            JOIN dbo.Customers c ON c.CustomerId = d.CustomerId
            LEFT JOIN dbo.Technicians t ON t.TechnicianId = r.TechnicianId
            WHERE r.IsArchived = @archived AND (@status IS NULL OR r.Status = @status)
              AND (@search = N'' OR CONVERT(nvarchar(12),r.RequestId) = @search
                   OR CHARINDEX(@search,c.Phone) > 0 OR CHARINDEX(@search,d.Model) > 0 OR CHARINDEX(@search,c.FullName) > 0
                   OR CHARINDEX(@search,d.SerialNumber) > 0 OR CHARINDEX(@search,r.Problem) > 0)
            ORDER BY r.CreatedAt DESC, r.RequestId DESC
            """, connection);
        command.Parameters.Add("@search", SqlDbType.NVarChar, 150).Value =
            InputRules.Optional(search, "Поиск", 150) ?? "";
        command.Parameters.Add("@status", SqlDbType.TinyInt).Value = (object?)status ?? DBNull.Value;
        command.Parameters.Add("@archived", SqlDbType.Bit).Value = archived;
        await using var reader = await command.ExecuteReaderAsync();
        var repairs = new List<Repair>();
        while (await reader.ReadAsync())
            repairs.Add(new Repair(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2),
                reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetByte(8),
                reader.GetDateTime(9), reader.GetDecimal(10), (byte[])reader.GetValue(11), reader.GetBoolean(12)));
        return repairs;
    }

    public async Task<IReadOnlyList<Technician>> ReadTechniciansAsync()
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand(
            "SELECT TechnicianId, FullName FROM dbo.Technicians ORDER BY FullName, TechnicianId", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var technicians = new List<Technician>();
        while (await reader.ReadAsync())
            technicians.Add(new Technician(reader.GetInt32(0), reader.GetString(1)));
        return technicians;
    }

    public async Task<int> AddTechnicianAsync(string name)
    {
        name = InputRules.Required(name, "ФИО мастера", 150);
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            INSERT dbo.Technicians(FullName) OUTPUT inserted.TechnicianId VALUES(@name)
            """, connection);
        command.Parameters.Add("@name", SqlDbType.NVarChar, 150).Value = name;
        return (int)(await command.ExecuteScalarAsync())!;
    }

    public async Task<IReadOnlyList<StatusEntry>> ReadHistoryAsync(int id)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            SELECT Status, ChangedAt FROM dbo.RequestStatusHistory WHERE RequestId = @id ORDER BY HistoryId
            """, connection);
        command.Parameters.Add("@id", SqlDbType.Int).Value = id;
        await using var reader = await command.ExecuteReaderAsync();
        var history = new List<StatusEntry>();
        while (await reader.ReadAsync())
            history.Add(new StatusEntry(reader.GetByte(0), reader.GetDateTime(1)));
        return history;
    }

    // original == null означает новую заявку; существующую проверяем по сохранённой версии строки.
    public async Task<int> SaveRepairAsync(Repair? original, RepairInput input, decimal? amount = null)
    {
        string problem = InputRules.Required(input.Problem, "Описание неисправности", 1000);
        string? diagnosis = InputRules.Optional(input.Diagnosis, "Диагностика", 1000);
        if (input.DeviceId <= 0) throw new InputException("Выберите устройство.");
        if (input.Status > 2) throw new InputException("Выберите допустимый статус.");
        if (original is not null && (original.Status == 2 || input.Status < original.Status))
            throw new InputException("Закрытую заявку нельзя изменить или вернуть на предыдущий этап.");
        if (original?.Archived == true)
            throw new InputException("Верните заявку из архива перед редактированием.");
        if (input.Status == 2 && diagnosis is null)
            throw new InputException("Перед закрытием заполните результат диагностики.");
        decimal total = amount ?? original?.Total ?? 0;
        if (total < 0 || total > 9999999999.99m || decimal.Round(total, 2) != total)
            throw new InputException("Сумма должна быть от 0 до 9 999 999 999,99 ₽ и содержать до двух знаков после запятой.");

        await using var connection = await OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            int id;
            if (original is null)
            {
                await using var insert = new SqlCommand("""
                    INSERT dbo.Requests(DeviceId,TechnicianId,Problem,Diagnosis,Status,ClosedAt)
                    OUTPUT inserted.RequestId VALUES(@device,@technician,@problem,@diagnosis,@status,
                        CASE WHEN @status=2 THEN SYSDATETIME() ELSE NULL END)
                    """, connection, transaction);
                AddRepairParameters(insert, input, problem, diagnosis);
                id = (int)(await insert.ExecuteScalarAsync())!;
            }
            else
            {
                // Блокировка и rowversion защищают от сохранения устаревшей карточки.
                await using var update = new SqlCommand("""
                    UPDATE dbo.Requests WITH (UPDLOCK, HOLDLOCK)
                    SET DeviceId=@device, TechnicianId=@technician, Problem=@problem, Diagnosis=@diagnosis,
                        Status=@status, ClosedAt=CASE WHEN @status=2 THEN SYSDATETIME() ELSE NULL END
                    WHERE RequestId=@id AND Version=@version AND Status<>2 AND IsArchived=0
                    """, connection, transaction);
                AddRepairParameters(update, input, problem, diagnosis);
                update.Parameters.Add("@id", SqlDbType.Int).Value = original.Id;
                update.Parameters.Add("@version", SqlDbType.Binary, 8).Value = original.Version;
                if (await update.ExecuteNonQueryAsync() != 1)
                    throw new InputException("Заявка уже изменена. Закройте карточку и обновите список.");
                id = original.Id;
            }

            // При изменении согласованной суммы заменяем состав услуг одной строкой стоимости ремонта.
            // Неизменённая сумма сохраняет прежнюю детализацию, включая демонстрационные данные.
            if (total != (original?.Total ?? 0))
                await SaveAgreedAmountAsync(connection, transaction, id, total);

            // Карточка и история статусов сохраняются вместе.
            if (original is null || original.Status != input.Status)
            {
                await using var history = new SqlCommand("""
                    INSERT dbo.RequestStatusHistory(RequestId,Status) VALUES(@id,@status)
                    """, connection, transaction);
                history.Parameters.Add("@id", SqlDbType.Int).Value = id;
                history.Parameters.Add("@status", SqlDbType.TinyInt).Value = input.Status;
                await history.ExecuteNonQueryAsync();
            }
            await transaction.CommitAsync();
            return id;
        }
        catch
        {
            if (transaction.Connection is not null)
                await transaction.RollbackAsync();
            throw;
        }
    }

    // Параметры передают пользовательский ввод отдельно от SQL; отсутствующие значения записываются как NULL.
    private static void AddRepairParameters(SqlCommand command, RepairInput input, string problem, string? diagnosis)
    {
        command.Parameters.Add("@device", SqlDbType.Int).Value = input.DeviceId;
        command.Parameters.Add("@technician", SqlDbType.Int).Value = (object?)input.TechnicianId ?? DBNull.Value;
        command.Parameters.Add("@problem", SqlDbType.NVarChar, 1000).Value = problem;
        command.Parameters.Add("@diagnosis", SqlDbType.NVarChar, 1000).Value = (object?)diagnosis ?? DBNull.Value;
        command.Parameters.Add("@status", SqlDbType.TinyInt).Value = input.Status;
    }

    // Цена в строке услуги фиксируется для конкретного заказа и не зависит от последующих цен справочника.
    private static async Task SaveAgreedAmountAsync(SqlConnection connection, SqlTransaction transaction, int id, decimal amount)
    {
        await using var command = new SqlCommand("""
            DELETE dbo.RequestServices WHERE RequestId=@id;
            IF @amount > 0
            BEGIN
                DECLARE @service int;
                SELECT @service=ServiceId FROM dbo.Services WITH (UPDLOCK,HOLDLOCK)
                WHERE Name=N'Согласованная стоимость ремонта';
                IF @service IS NULL
                BEGIN
                    INSERT dbo.Services(Name,Price) VALUES(N'Согласованная стоимость ремонта',@amount);
                    SET @service=CONVERT(int,SCOPE_IDENTITY());
                END;
                INSERT dbo.RequestServices(RequestId,ServiceId,Quantity,UnitPrice) VALUES(@id,@service,1,@amount);
            END;
            UPDATE dbo.Requests SET Total=@amount WHERE RequestId=@id;
            """, connection, transaction);
        command.Parameters.Add("@id", SqlDbType.Int).Value = id;
        var price = command.Parameters.Add("@amount", SqlDbType.Decimal);
        price.Precision = 12;
        price.Scale = 2;
        price.Value = amount;
        await command.ExecuteNonQueryAsync();
    }

    public Task SetArchivedAsync(Repair original, bool archived) => SetArchivedAsync([original], archived);

    public async Task SetArchivedAsync(IReadOnlyList<Repair> repairs, bool archived)
    {
        if (repairs.Count == 0) throw new InputException("Выберите заявки.");
        await using var connection = await OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            // Группа сохраняется целиком. Одинаковый порядок блокировок снижает вероятность взаимоблокировки.
            foreach (var repair in repairs.OrderBy(repair => repair.Id))
            {
                await using var command = new SqlCommand("""
                    UPDATE dbo.Requests SET IsArchived=@archived
                    WHERE RequestId=@id AND Version=@version AND IsArchived<>@archived
                    """, connection, transaction);
                command.Parameters.Add("@id", SqlDbType.Int).Value = repair.Id;
                command.Parameters.Add("@version", SqlDbType.Binary, 8).Value = repair.Version;
                command.Parameters.Add("@archived", SqlDbType.Bit).Value = archived;
                if (await command.ExecuteNonQueryAsync() != 1)
                    throw new InputException("Одна из заявок изменилась. Обновите список и повторите действие для группы.");
            }
            await transaction.CommitAsync();
        }
        catch
        {
            if (transaction.Connection is not null) await transaction.RollbackAsync();
            throw;
        }
    }

    // Для смены статуса в таблице используется отдельная операция с записью истории в одной транзакции.
    public async Task ChangeRepairStatusAsync(Repair original, byte status)
    {
        if (status > 2) throw new InputException("Выберите допустимый статус.");
        if (original.Archived) throw new InputException("Верните заявку из архива перед изменением статуса.");
        if (status == original.Status) return;
        if (status == 2 && string.IsNullOrWhiteSpace(original.Diagnosis))
            throw new InputException("Для закрытия откройте карточку и заполните диагностику.");

        await using var connection = await OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            // Смена статуса не изменяет мастера, стоимость и описание ремонта.
            await using var update = new SqlCommand("""
                UPDATE dbo.Requests WITH (UPDLOCK,HOLDLOCK)
                SET Status=@status, ClosedAt=CASE WHEN @status=2 THEN SYSDATETIME() ELSE NULL END
                WHERE RequestId=@id AND Version=@version AND IsArchived=0
                """, connection, transaction);
            update.Parameters.Add("@id", SqlDbType.Int).Value = original.Id;
            update.Parameters.Add("@version", SqlDbType.Binary, 8).Value = original.Version;
            update.Parameters.Add("@status", SqlDbType.TinyInt).Value = status;
            if (await update.ExecuteNonQueryAsync() != 1)
                throw new InputException("Заявка изменилась. Обновите список и повторите выбор статуса.");

            await using var history = new SqlCommand("""
                INSERT dbo.RequestStatusHistory(RequestId,Status) VALUES(@id,@status)
                """, connection, transaction);
            history.Parameters.Add("@id", SqlDbType.Int).Value = original.Id;
            history.Parameters.Add("@status", SqlDbType.TinyInt).Value = status;
            await history.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            if (transaction.Connection is not null) await transaction.RollbackAsync();
            throw;
        }
    }

    // Прежние вызовы удаления тоже перемещают заявку в архив вместе с её историей и услугами.
    public Task DeleteRepairAsync(Repair original) => SetArchivedAsync(original, true);

    public async Task DeleteCustomerAsync(int id)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("DELETE dbo.Customers WHERE CustomerId=@id", connection);
        command.Parameters.Add("@id", SqlDbType.Int).Value = id;
        if (await command.ExecuteNonQueryAsync() != 1) throw new InputException("Клиент уже удалён. Обновите список.");
    }

    public async Task DeleteDeviceAsync(int id)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("DELETE dbo.Devices WHERE DeviceId=@id", connection);
        command.Parameters.Add("@id", SqlDbType.Int).Value = id;
        if (await command.ExecuteNonQueryAsync() != 1) throw new InputException("Устройство уже удалено. Обновите список.");
    }
}

internal sealed record Technician(int Id, string FullName);
internal sealed record RepairInput(int DeviceId, int? TechnicianId, string Problem, string Diagnosis, byte Status);
internal sealed record Repair(int Id, int DeviceId, string DeviceModel, string CustomerName,
    int? TechnicianId, string? TechnicianName, string Problem, string? Diagnosis,
    byte Status, DateTime CreatedAt, decimal Total, byte[] Version, bool Archived)
{
    public string StatusLabel => RepairStates.Label(Status);
}
internal sealed record StatusEntry(byte Status, DateTime ChangedAt)
{
    public string StatusLabel => RepairStates.Label(Status);
}
public sealed record StatusChoice(byte? Value, string Label);

internal static class RepairStates
{
    public static string Label(byte status) => status switch
    {
        0 => "Новая", 1 => "В работе", 2 => "Закрыта",
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };
}

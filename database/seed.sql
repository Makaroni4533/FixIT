-- Каждый ручной запуск добавляет новый набор примеров, сохраняя существующие данные.
USE FixIT_2026;
GO
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;

SET NOCOUNT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    -- Уникальная метка исключает совпадение серийных номеров между запусками.
    DECLARE @Batch nvarchar(32) = REPLACE(CONVERT(nvarchar(36), NEWID()), N'-', N'');
    DECLARE @Now datetime2(0) = SYSDATETIME();

    -- Получаем Id сразу после INSERT: одинаковые имена в старых данных не мешают связям.
    -- Поле Phone в текущем интерфейсе подписано «Устройство» и содержит его название.
    INSERT dbo.Customers (FullName, Phone) VALUES (N'Учебный клиент Алексей', N'Ноутбук Lenovo');
    DECLARE @Alex int = CONVERT(int, SCOPE_IDENTITY());
    INSERT dbo.Customers (FullName, Phone) VALUES (N'Учебный клиент Ирина', N'Телефон Samsung');
    DECLARE @Irina int = CONVERT(int, SCOPE_IDENTITY());

    INSERT dbo.Devices (CustomerId, Model, SerialNumber)
    VALUES (@Alex, N'Ноутбук Lenovo', N'DEMO-LENOVO-' + @Batch);
    DECLARE @Laptop int = CONVERT(int, SCOPE_IDENTITY());
    INSERT dbo.Devices (CustomerId, Model, SerialNumber)
    VALUES (@Irina, N'Телефон Samsung', N'DEMO-SAMSUNG-' + @Batch);
    DECLARE @Phone int = CONVERT(int, SCOPE_IDENTITY());

    INSERT dbo.Technicians (FullName) VALUES (N'Учебный мастер Анна');
    DECLARE @Master int = CONVERT(int, SCOPE_IDENTITY());
    INSERT dbo.Technicians (FullName) VALUES (N'Учебный мастер Денис');

    DECLARE @DemoServices TABLE (Name nvarchar(150) PRIMARY KEY, Price decimal(12,2) NOT NULL);
    INSERT @DemoServices (Name, Price) VALUES
        (N'Диагностика', 800), (N'Чистка системы охлаждения', 1800), (N'Замена разъёма', 2500);

    -- Уже существующие услуги используем повторно, не меняя их названия и цены.
    -- Блокировки защищают проверку отсутствия услуги при одновременных запусках.
    INSERT dbo.Services (Name, Price)
    SELECT demo.Name, demo.Price FROM @DemoServices demo
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.Services existing WITH (UPDLOCK, HOLDLOCK) WHERE existing.Name = demo.Name
    );
    DECLARE @AddedServices int = @@ROWCOUNT;

    INSERT dbo.Requests (DeviceId, Problem, CreatedAt)
    VALUES (@Phone, N'Телефон не заряжается', @Now);
    DECLARE @New int = CONVERT(int, SCOPE_IDENTITY());
    INSERT dbo.Requests (DeviceId, TechnicianId, Problem, Diagnosis, Status, CreatedAt, ClosedAt, Total)
    VALUES (@Laptop, @Master, N'Ноутбук перегревался', N'Очищена система охлаждения',
        2, DATEADD(day,-1,@Now), @Now, 2600);
    DECLARE @Closed int = CONVERT(int, SCOPE_IDENTITY());

    -- Учебная заявка сохраняет собственные цены 800 + 1800 ₽ независимо от цен каталога.
    INSERT dbo.RequestServices (RequestId, ServiceId, Quantity, UnitPrice)
    SELECT @Closed, service.ServiceId, 1, demo.Price
    FROM @DemoServices demo JOIN dbo.Services service ON service.Name = demo.Name
    WHERE demo.Name IN (N'Диагностика', N'Чистка системы охлаждения');

    -- История создаётся только для новых заявок; прежние записи истории не затрагиваются.
    INSERT dbo.RequestStatusHistory (RequestId, Status, ChangedAt) VALUES
        (@New, 0, @Now), (@Closed, 0, DATEADD(day,-1,@Now)), (@Closed, 2, @Now);

    COMMIT;
    SELECT 2 AS AddedCustomers, 2 AS AddedDevices, 2 AS AddedTechnicians,
        2 AS AddedRequests, @AddedServices AS AddedServices;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK;
    THROW;
END CATCH;
GO

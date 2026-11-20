-- Демонстрационное наполнение запускается отдельно от создания схемы.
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

IF EXISTS (SELECT 1 FROM dbo.Customers)
   OR EXISTS (SELECT 1 FROM dbo.Devices)
   OR EXISTS (SELECT 1 FROM dbo.Technicians)
   OR EXISTS (SELECT 1 FROM dbo.Services)
   OR EXISTS (SELECT 1 FROM dbo.Requests)
    THROW 50002, N'Для демонстрационного наполнения нужна пустая база.', 1;

BEGIN TRANSACTION;
INSERT dbo.Customers (FullName, Phone) VALUES
(N'Учебный клиент Алексей', N'+7 000 000-00-01'),
(N'Учебный клиент Ирина', N'+7 000 000-00-02');

DECLARE @Alex int = (SELECT CustomerId FROM dbo.Customers WHERE FullName = N'Учебный клиент Алексей');
DECLARE @Irina int = (SELECT CustomerId FROM dbo.Customers WHERE FullName = N'Учебный клиент Ирина');
INSERT dbo.Devices (CustomerId, Model, SerialNumber) VALUES
(@Alex, N'Ноутбук Lenovo', N'DEMO-LENOVO-01'),
(@Irina, N'Телефон Samsung', N'DEMO-SAMSUNG-01');
INSERT dbo.Technicians (FullName) VALUES (N'Учебный мастер Анна'), (N'Учебный мастер Денис');
INSERT dbo.Services (Name, Price) VALUES
(N'Диагностика', 800), (N'Чистка системы охлаждения', 1800), (N'Замена разъёма', 2500);

DECLARE @Laptop int = (SELECT DeviceId FROM dbo.Devices WHERE SerialNumber = N'DEMO-LENOVO-01');
DECLARE @Phone int = (SELECT DeviceId FROM dbo.Devices WHERE SerialNumber = N'DEMO-SAMSUNG-01');
DECLARE @Master int = (SELECT TechnicianId FROM dbo.Technicians WHERE FullName = N'Учебный мастер Анна');
DECLARE @Now datetime2(0) = SYSDATETIME();
INSERT dbo.Requests (DeviceId, Problem, CreatedAt) VALUES (@Phone, N'Телефон не заряжается', @Now);
INSERT dbo.Requests (DeviceId, TechnicianId, Problem, Diagnosis, Status, CreatedAt, ClosedAt, Total)
VALUES (@Laptop, @Master, N'Ноутбук перегревался', N'Очищена система охлаждения', 2, DATEADD(day,-1,@Now), @Now, 2600);
DECLARE @Closed int = CONVERT(int, SCOPE_IDENTITY());
INSERT dbo.RequestServices (RequestId, ServiceId, Quantity, UnitPrice)
SELECT @Closed, ServiceId, 1, Price FROM dbo.Services
WHERE Name IN (N'Диагностика', N'Чистка системы охлаждения');
INSERT dbo.RequestStatusHistory (RequestId, Status, ChangedAt)
SELECT RequestId, 0, CreatedAt FROM dbo.Requests;
INSERT dbo.RequestStatusHistory (RequestId, Status, ChangedAt) VALUES (@Closed, 2, @Now);
COMMIT;
GO

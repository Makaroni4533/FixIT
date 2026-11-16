USE FixIT;
GO
SET XACT_ABORT ON;
BEGIN TRANSACTION;

INSERT dbo.Customers (FullName, Phone) VALUES
    (N'Алексей Орлов', N'+7 900 000-01-01'),
    (N'Ирина Соколова', N'+7 900 000-01-02'),
    (N'Михаил Волков', N'+7 900 000-01-03');

INSERT dbo.Devices (CustomerId, Model, SerialNumber)
SELECT c.CustomerId, d.Model, d.SerialNumber
FROM (VALUES
    (N'Алексей Орлов', N'Lenovo ThinkPad E14', N'TP-E14-001'),
    (N'Ирина Соколова', N'Samsung Galaxy A55', N'GA55-002'),
    (N'Михаил Волков', N'Dell UltraSharp U2422H', N'DL24-003')
) d(FullName, Model, SerialNumber)
JOIN dbo.Customers c ON c.FullName = d.FullName;

INSERT dbo.Technicians (FullName) VALUES (N'Анна Крылова'), (N'Денис Лебедев');
INSERT dbo.Services (Name, Price) VALUES
    (N'Диагностика', 800), (N'Чистка системы охлаждения', 1800),
    (N'Замена разъёма питания', 2500), (N'Восстановление ПО', 1500);

DECLARE @Now datetime2(0) = SYSDATETIME();
DECLARE @TechnicianId int = (SELECT TechnicianId FROM dbo.Technicians WHERE FullName = N'Анна Крылова');

INSERT dbo.Requests (DeviceId, TechnicianId, Problem, Diagnosis, Status, CreatedAt, ClosedAt, Total)
SELECT d.DeviceId, v.TechnicianId, v.Problem, v.Diagnosis, v.Status,
    DATEADD(day, v.OffsetDays, @Now), IIF(v.Status = 2, @Now, NULL), 0
FROM (VALUES
    (N'TP-E14-001', @TechnicianId, N'Ноутбук перегревается', N'Загрязнена система охлаждения', 1, -2),
    (N'GA55-002', NULL, N'Телефон не заряжается', NULL, 0, -1),
    (N'DL24-003', @TechnicianId, N'Монитор не включался', N'Повреждён разъём питания', 2, -3)
) v(SerialNumber, TechnicianId, Problem, Diagnosis, Status, OffsetDays)
JOIN dbo.Devices d ON d.SerialNumber = v.SerialNumber;

INSERT dbo.RequestServices (RequestId, ServiceId, Quantity, UnitPrice)
SELECT r.RequestId, s.ServiceId, 1, s.Price
FROM dbo.Requests r CROSS JOIN dbo.Services s
WHERE r.Status = 2 AND s.Name IN (N'Диагностика', N'Замена разъёма питания');

UPDATE r SET Total = totals.Amount
FROM dbo.Requests r
CROSS APPLY (
    SELECT SUM(rs.Quantity * rs.UnitPrice) AS Amount
    FROM dbo.RequestServices rs WHERE rs.RequestId = r.RequestId
) totals WHERE totals.Amount IS NOT NULL;

INSERT dbo.RequestStatusHistory (RequestId, Status, ChangedAt)
SELECT RequestId, 0, CreatedAt FROM dbo.Requests;
INSERT dbo.RequestStatusHistory (RequestId, Status, ChangedAt)
SELECT RequestId, 1, DATEADD(hour, 1, CreatedAt) FROM dbo.Requests WHERE Status IN (1, 2);
INSERT dbo.RequestStatusHistory (RequestId, Status, ChangedAt)
SELECT RequestId, 2, ClosedAt FROM dbo.Requests WHERE Status = 2;

COMMIT;
GO

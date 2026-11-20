-- Выполняется один раз для новой базы. Существующие таблицы сохраняются.
USE master;
GO
IF DB_ID(N'FixIT_2026') IS NULL CREATE DATABASE FixIT_2026;
GO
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

IF EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0)
    THROW 50001, N'База уже содержит таблицы. Используйте существующую схему или выберите новую пустую базу.', 1;

BEGIN TRANSACTION;

CREATE TABLE dbo.Customers (
    CustomerId int IDENTITY PRIMARY KEY,
    FullName nvarchar(150) NOT NULL CHECK (LEN(TRIM(FullName)) > 0),
    Phone nvarchar(30) NOT NULL CHECK (LEN(TRIM(Phone)) > 0)
);

CREATE TABLE dbo.Devices (
    DeviceId int IDENTITY PRIMARY KEY,
    CustomerId int NOT NULL REFERENCES dbo.Customers(CustomerId),
    Model nvarchar(150) NOT NULL CHECK (LEN(TRIM(Model)) > 0),
    SerialNumber nvarchar(100) NULL CHECK (SerialNumber IS NULL OR LEN(TRIM(SerialNumber)) > 0)
);
CREATE INDEX IX_Devices_Customer ON dbo.Devices(CustomerId);
-- Пустой серийный номер передаётся приложением как NULL.
CREATE UNIQUE INDEX UX_Devices_Serial ON dbo.Devices(SerialNumber) WHERE SerialNumber IS NOT NULL;

CREATE TABLE dbo.Technicians (
    TechnicianId int IDENTITY PRIMARY KEY,
    FullName nvarchar(150) NOT NULL CHECK (LEN(TRIM(FullName)) > 0)
);

CREATE TABLE dbo.Services (
    ServiceId int IDENTITY PRIMARY KEY,
    Name nvarchar(150) NOT NULL UNIQUE CHECK (LEN(TRIM(Name)) > 0),
    Price decimal(12,2) NOT NULL CHECK (Price > 0)
);

CREATE TABLE dbo.Requests (
    RequestId int IDENTITY PRIMARY KEY,
    DeviceId int NOT NULL REFERENCES dbo.Devices(DeviceId),
    TechnicianId int NULL REFERENCES dbo.Technicians(TechnicianId),
    Problem nvarchar(1000) NOT NULL CHECK (LEN(TRIM(Problem)) > 0),
    Diagnosis nvarchar(1000) NULL,
    Status tinyint NOT NULL DEFAULT 0 CHECK (Status IN (0,1,2)),
    CreatedAt datetime2(0) NOT NULL DEFAULT SYSDATETIME(),
    ClosedAt datetime2(0) NULL,
    Total decimal(16,2) NOT NULL DEFAULT 0 CHECK (Total >= 0),
    IsArchived bit NOT NULL DEFAULT 0,
    Version rowversion NOT NULL,
    CONSTRAINT CK_Requests_Closed CHECK (
        (Status = 2 AND Diagnosis IS NOT NULL AND LEN(TRIM(Diagnosis)) > 0 AND ClosedAt IS NOT NULL)
        OR (Status <> 2 AND ClosedAt IS NULL)
    ),
    CONSTRAINT CK_Requests_Dates CHECK (ClosedAt IS NULL OR ClosedAt >= CreatedAt),
    CONSTRAINT CK_Requests_Archive CHECK (IsArchived = 0 OR Status = 2)
);
CREATE INDEX IX_Requests_Device ON dbo.Requests(DeviceId);
CREATE INDEX IX_Requests_Status ON dbo.Requests(IsArchived, Status);

-- Цена фиксируется при добавлении услуги и сохраняется при изменении каталога.
CREATE TABLE dbo.RequestServices (
    RequestId int NOT NULL REFERENCES dbo.Requests(RequestId),
    ServiceId int NOT NULL REFERENCES dbo.Services(ServiceId),
    Quantity smallint NOT NULL CHECK (Quantity BETWEEN 1 AND 99),
    UnitPrice decimal(12,2) NOT NULL CHECK (UnitPrice > 0),
    PRIMARY KEY (RequestId, ServiceId)
);

CREATE TABLE dbo.RequestStatusHistory (
    HistoryId int IDENTITY PRIMARY KEY,
    RequestId int NOT NULL REFERENCES dbo.Requests(RequestId),
    Status tinyint NOT NULL CHECK (Status IN (0,1,2)),
    ChangedAt datetime2(0) NOT NULL DEFAULT SYSDATETIME()
);
CREATE INDEX IX_History_Request ON dbo.RequestStatusHistory(RequestId, HistoryId);

COMMIT;
GO

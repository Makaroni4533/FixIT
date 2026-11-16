USE master;
GO
IF DB_ID(N'FixIT') IS NULL
    CREATE DATABASE FixIT;
GO
USE FixIT;
GO
SET XACT_ABORT ON;
BEGIN TRANSACTION;

CREATE TABLE dbo.Customers (
    CustomerId int IDENTITY PRIMARY KEY,
    FullName nvarchar(120) NOT NULL CHECK (LEN(TRIM(FullName)) > 0),
    Phone nvarchar(30) NOT NULL CHECK (LEN(TRIM(Phone)) > 0)
);

CREATE TABLE dbo.Devices (
    DeviceId int IDENTITY PRIMARY KEY,
    CustomerId int NOT NULL REFERENCES dbo.Customers(CustomerId),
    Model nvarchar(120) NOT NULL CHECK (LEN(TRIM(Model)) > 0),
    SerialNumber nvarchar(80) NULL
);
CREATE INDEX IX_Devices_Customer ON dbo.Devices(CustomerId);
CREATE UNIQUE INDEX UX_Devices_SerialNumber ON dbo.Devices(SerialNumber)
    WHERE SerialNumber IS NOT NULL;

CREATE TABLE dbo.Technicians (
    TechnicianId int IDENTITY PRIMARY KEY,
    FullName nvarchar(120) NOT NULL
);

CREATE TABLE dbo.Services (
    ServiceId int IDENTITY PRIMARY KEY,
    Name nvarchar(120) NOT NULL UNIQUE,
    Price decimal(12,2) NOT NULL CHECK (Price > 0)
);

CREATE TABLE dbo.Requests (
    RequestId int IDENTITY PRIMARY KEY,
    DeviceId int NOT NULL REFERENCES dbo.Devices(DeviceId),
    TechnicianId int NULL REFERENCES dbo.Technicians(TechnicianId),
    Problem nvarchar(500) NOT NULL CHECK (LEN(TRIM(Problem)) > 0),
    Diagnosis nvarchar(500) NULL,
    Status tinyint NOT NULL DEFAULT 0 CHECK (Status IN (0, 1, 2)),
    CreatedAt datetime2(0) NOT NULL DEFAULT SYSDATETIME(),
    ClosedAt datetime2(0) NULL,
    Total decimal(16,2) NOT NULL DEFAULT 0 CHECK (Total >= 0),
    IsArchived bit NOT NULL DEFAULT 0,
    CONSTRAINT CK_Requests_Closed CHECK (
        (Status = 2 AND Diagnosis IS NOT NULL AND LEN(TRIM(Diagnosis)) > 0 AND ClosedAt IS NOT NULL)
        OR (Status <> 2 AND ClosedAt IS NULL)
    ),
    CONSTRAINT CK_Requests_Archived CHECK (IsArchived = 0 OR Status = 2)
);
CREATE INDEX IX_Requests_Device ON dbo.Requests(DeviceId);
CREATE INDEX IX_Requests_ClosedAt ON dbo.Requests(ClosedAt) WHERE ClosedAt IS NOT NULL;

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
    Status tinyint NOT NULL CHECK (Status IN (0, 1, 2)),
    ChangedAt datetime2(0) NOT NULL DEFAULT SYSDATETIME()
);
CREATE INDEX IX_RequestStatusHistory_Request ON dbo.RequestStatusHistory(RequestId, HistoryId);

COMMIT;
GO

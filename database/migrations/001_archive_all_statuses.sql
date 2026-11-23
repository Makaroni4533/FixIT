-- Разрешаем архивирование заявок с любым статусом в уже установленной базе.
USE FixIT_2026;
GO
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM sys.check_constraints
           WHERE name = N'CK_Requests_Archive' AND parent_object_id = OBJECT_ID(N'dbo.Requests'))
    ALTER TABLE dbo.Requests DROP CONSTRAINT CK_Requests_Archive;
COMMIT;
GO

-- 028 · El documento de identidad del inquilino puede ser un carné de extranjería (hasta 12
-- dígitos) o uno de los documentos cortos que vienen de FoxPro. Padron.DNI ya es nvarchar(15);
-- CtaCte y Movimiento se quedaron cortos y truncaban al generar cuotas o cobrar.
SET NOCOUNT ON;
GO

IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.CtaCte') AND name = 'DNI' AND max_length < 30)
BEGIN
    ALTER TABLE dbo.CtaCte ALTER COLUMN DNI nvarchar(15) NULL;
    PRINT 'CtaCte.DNI ampliado a nvarchar(15)';
END
GO

IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.Movimiento') AND name = 'DNI' AND max_length < 30)
BEGIN
    ALTER TABLE dbo.Movimiento ALTER COLUMN DNI nvarchar(15) NULL;
    PRINT 'Movimiento.DNI ampliado a nvarchar(15)';
END
GO

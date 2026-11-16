-- Migration 013: Soft delete en Padron
--
-- Agrega BorradoLogico (BIT) + FechaBorrado (DATETIME2) a dbo.Padron.
-- Crea la vista dbo.PadronActivo que filtra registros borrados lógicamente.
-- El backend usa dbo.PadronActivo para todos los SELECTs; dbo.Padron solo
-- para INSERT/UPDATE y operaciones administrativas que necesiten ver todo.
--
-- Al final del script se marcan como borrados los registros VENCIDO con
-- FechaFin de más de 1 año atrás (FechaFin < HOY - 1 año).
-- Los 58 registros ACTUAL con fecha vencida NO se tocan aquí — requieren
-- revisión manual antes de archivarlos.
--
-- Ejecutar con backup previo.

BEGIN TRANSACTION;

-- 1. Agregar columnas si no existen
IF NOT EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID('dbo.Padron') AND name = 'BorradoLogico'
)
BEGIN
    ALTER TABLE dbo.Padron
        ADD BorradoLogico BIT NOT NULL DEFAULT 0;
    PRINT 'Columna BorradoLogico agregada.';
END
ELSE
    PRINT 'Columna BorradoLogico ya existe.';

IF NOT EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID('dbo.Padron') AND name = 'FechaBorrado'
)
BEGIN
    ALTER TABLE dbo.Padron
        ADD FechaBorrado DATETIME2 NULL;
    PRINT 'Columna FechaBorrado agregada.';
END
ELSE
    PRINT 'Columna FechaBorrado ya existe.';

-- 2. Crear/reemplazar la vista PadronActivo
IF OBJECT_ID('dbo.PadronActivo', 'V') IS NOT NULL
    DROP VIEW dbo.PadronActivo;
COMMIT TRANSACTION;

-- CREATE VIEW no puede ir dentro de una transacción con otros DDL en SQL Server
GO
CREATE VIEW dbo.PadronActivo AS
    SELECT * FROM dbo.Padron WHERE BorradoLogico = 0;
GO

BEGIN TRANSACTION;
PRINT 'Vista dbo.PadronActivo creada/actualizada.';

-- 3. Marcar como borrados los registros VENCIDO con FechaFin > 1 año atrás
DECLARE @Corte DATETIME2 = DATEADD(YEAR, -1, GETUTCDATE());
DECLARE @Marcados INT;

UPDATE dbo.Padron
SET BorradoLogico = 1,
    FechaBorrado  = GETUTCDATE()
WHERE Situacion = 'VENCIDO'
  AND FechaFin  < @Corte
  AND BorradoLogico = 0;   -- idempotente

SET @Marcados = @@ROWCOUNT;
PRINT CAST(@Marcados AS VARCHAR) + ' registros VENCIDO marcados como BorradoLogico=1.';

-- Verificación final
SELECT
    BorradoLogico,
    COUNT(*) AS Cantidad,
    CONVERT(date, MIN(FechaFin)) AS FinMin,
    CONVERT(date, MAX(FechaFin)) AS FinMax
FROM dbo.Padron
GROUP BY BorradoLogico
ORDER BY BorradoLogico;

COMMIT TRANSACTION;

-- NOTA: Los 58 registros con Situacion='ACTUAL' y FechaFin expirada NO fueron
-- tocados. Revisarlos manualmente antes de archivarlos:
--
-- SELECT PadronId, Puesto, Reg, Nombre, FechaFin
-- FROM dbo.Padron
-- WHERE Situacion = 'ACTUAL' AND FechaFin < DATEADD(YEAR,-1,GETUTCDATE())
-- ORDER BY FechaFin;

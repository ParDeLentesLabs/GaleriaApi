-- Migration 012: Reg irrepetible via SQL Server SEQUENCE + UNIQUE constraint
--
-- Problema anterior:
--   CrearAsync  usaba MAX(Reg)+1  → race condition si dos inserciones simultáneas.
--   RenovarAsync usaba COUNT(*)+21 → puede repetir si hay gaps por borrados.
--
-- Solución:
--   1. Crear SEQUENCE dbo.PadronRegSeq que empiece por encima del MAX actual.
--   2. Agregar UNIQUE (EmpresaId, Reg) para que la DB rechace cualquier duplicado.
--   3. Backend usa NEXT VALUE FOR dbo.PadronRegSeq en lugar de MAX+1 o COUNT+21.
--
-- PREREQUISITO: ejecutar 011_fix_padron_reg_null.sql antes de este script.
-- Ejecutar con backup previo.

BEGIN TRANSACTION;

-- 1. Calcular el punto de inicio para la SEQUENCE (MAX actual + 500 de margen).
DECLARE @MaxReg int;
SELECT @MaxReg = ISNULL(MAX(Reg), 0) FROM dbo.Padron;

DECLARE @StartVal int = @MaxReg + 500;  -- margen amplio para no chocar con FoxPro

-- 2. Crear SEQUENCE si no existe.
IF NOT EXISTS (SELECT 1 FROM sys.sequences WHERE object_id = OBJECT_ID('dbo.PadronRegSeq'))
BEGIN
    DECLARE @sql nvarchar(500) = N'
        CREATE SEQUENCE dbo.PadronRegSeq
            AS INT
            START WITH '  + CAST(@StartVal AS nvarchar(20)) + N'
            INCREMENT BY 1
            MINVALUE 1
            NO MAXVALUE
            NO CYCLE
            CACHE 50;';
    EXEC sp_executesql @sql;
    PRINT 'SEQUENCE dbo.PadronRegSeq creada. Start = ' + CAST(@StartVal AS varchar(20));
END
ELSE
BEGIN
    PRINT 'SEQUENCE dbo.PadronRegSeq ya existe — no se modifica.';
END;

-- 3. Agregar UNIQUE (EmpresaId, Reg) si no existe.
--    Requiere que todos los Reg sean NOT NULL (migración 011 ya lo garantiza).
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.Padron')
      AND name = 'UQ_Padron_EmpresaId_Reg'
)
BEGIN
    -- Verificar que no haya duplicados antes de crear la constraint.
    DECLARE @Dupes int;
    SELECT @Dupes = COUNT(*)
    FROM (
        SELECT EmpresaId, Reg, COUNT(*) AS Cnt
        FROM dbo.Padron
        WHERE Reg IS NOT NULL
        GROUP BY EmpresaId, Reg
        HAVING COUNT(*) > 1
    ) x;

    IF @Dupes > 0
    BEGIN
        ROLLBACK TRANSACTION;
        RAISERROR('Existen %d pares (EmpresaId, Reg) duplicados en Padron. Ejecuta 011 primero y solucionalos antes de crear el UNIQUE constraint.', 16, 1, @Dupes);
        RETURN;
    END;

    ALTER TABLE dbo.Padron
        ADD CONSTRAINT UQ_Padron_EmpresaId_Reg UNIQUE (EmpresaId, Reg);
    PRINT 'UNIQUE constraint UQ_Padron_EmpresaId_Reg creada.';
END
ELSE
BEGIN
    PRINT 'UNIQUE constraint UQ_Padron_EmpresaId_Reg ya existe — no se modifica.';
END;

COMMIT TRANSACTION;

-- Verificación final
SELECT
    'SEQUENCE'  AS Tipo,
    CAST(current_value AS varchar(20)) AS Valor_actual,
    CAST(start_value   AS varchar(20)) AS Inicio,
    CAST(increment     AS varchar(20)) AS Incremento
FROM sys.sequences
WHERE object_id = OBJECT_ID('dbo.PadronRegSeq')
UNION ALL
SELECT
    'MAX Reg en Padron' AS Tipo,
    CAST(ISNULL(MAX(Reg),0) AS varchar(20)),
    NULL, NULL
FROM dbo.Padron;

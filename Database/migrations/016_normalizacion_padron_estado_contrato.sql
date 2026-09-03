-- =============================================================
-- MIGRACIÓN 016 — Normalización Fase 2: Padron.EstadoContrato
-- Unifica Situacion + Libre en un solo campo tipado con CHECK
-- Ejecutar después de 015
-- =============================================================

-- ---------------------------------------------------------------
-- 1. Agregar EstadoContrato NVARCHAR(20) (distinto de Estado bit)
-- ---------------------------------------------------------------
IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'Padron' AND COLUMN_NAME = 'EstadoContrato'
)
BEGIN
    ALTER TABLE dbo.Padron ADD EstadoContrato NVARCHAR(20) NULL;
    PRINT '[016] Columna Padron.EstadoContrato agregada.';
END
ELSE
    PRINT '[016] Padron.EstadoContrato ya existe — skip.';
GO

-- ---------------------------------------------------------------
-- 2. Poblar EstadoContrato desde Situacion + Libre existentes
-- ---------------------------------------------------------------
UPDATE dbo.Padron
SET EstadoContrato = CASE
    WHEN Situacion = 'ACTUAL'               THEN 'ACTIVO'
    WHEN Situacion = 'VENCIDO'              THEN 'VENCIDO'
    WHEN Situacion = 'LIBRE'                THEN 'LIBRE'
    WHEN Libre = 'S'                        THEN 'LIBRE'
    WHEN Situacion IS NULL OR Situacion = '' THEN 'LIBRE'
    ELSE 'LIBRE'
END
WHERE EstadoContrato IS NULL;

PRINT '[016] EstadoContrato poblado: ' + CAST(@@ROWCOUNT AS VARCHAR) + ' filas.';
GO

-- ---------------------------------------------------------------
-- 3. Hacer NOT NULL con default para nuevos registros
-- ---------------------------------------------------------------
IF EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'Padron' AND COLUMN_NAME = 'EstadoContrato' AND IS_NULLABLE = 'YES'
)
BEGIN
    ALTER TABLE dbo.Padron ALTER COLUMN EstadoContrato NVARCHAR(20) NOT NULL;
    PRINT '[016] EstadoContrato ahora NOT NULL.';
END
GO

-- ---------------------------------------------------------------
-- 4. CHECK constraint: solo valores válidos
-- ---------------------------------------------------------------
IF NOT EXISTS (
    SELECT 1 FROM sys.check_constraints
    WHERE name = 'CK_Padron_EstadoContrato'
)
BEGIN
    ALTER TABLE dbo.Padron
    ADD CONSTRAINT CK_Padron_EstadoContrato
    CHECK (EstadoContrato IN ('ACTIVO', 'VENCIDO', 'LIBRE', 'ANULADO'));
    PRINT '[016] CHECK constraint CK_Padron_EstadoContrato creada.';
END
ELSE
    PRINT '[016] CHECK constraint ya existe — skip.';
GO

-- ---------------------------------------------------------------
-- 5. Agregar columna EstadoContrato a la vista vTiendaEstado
--    (re-crear la vista para incluir el nuevo campo)
-- ---------------------------------------------------------------
CREATE OR ALTER VIEW dbo.vTiendaEstado AS
SELECT
    t.TiendaId,
    t.EmpresaId,
    t.Codigo,
    t.PisoId,
    t.PisoTexto,
    t.Metraje,
    t.Orden,
    t.CreatedAt,
    p.PadronId,
    p.InquilinoId,
    i.Nombre           AS NombreInquilino,
    i.Dni              AS Dni,
    i.Ruc              AS Ruc,
    i.Telefono         AS Telefono,
    i.Celular          AS Celular,
    p.MontoAlquiler,
    p.FechaInicio,
    p.FechaFin,
    p.Moneda,
    p.EstadoContrato,
    CASE
        WHEN p.PadronId IS NULL                  THEN 'LIBRE'
        WHEN p.EstadoContrato = 'ACTIVO'         THEN 'ACTUAL'
        WHEN p.EstadoContrato = 'VENCIDO'        THEN 'VENCIDO'
        ELSE 'LIBRE'
    END                AS Situacion,
    CASE
        WHEN p.PadronId IS NULL OR p.EstadoContrato IN ('LIBRE','ANULADO') THEN 'S'
        ELSE 'N'
    END                AS EsLibre
FROM dbo.Tienda t
LEFT JOIN dbo.Padron p
    ON  p.TiendaId       = t.TiendaId
    AND p.BorradoLogico  = 0
    AND p.EstadoContrato IN ('ACTIVO', 'VENCIDO')
LEFT JOIN dbo.Inquilino i
    ON i.InquilinoId = p.InquilinoId;
GO
PRINT '[016] Vista vTiendaEstado actualizada con EstadoContrato.';
GO

-- ---------------------------------------------------------------
-- 6. Verificación
-- ---------------------------------------------------------------
SELECT EstadoContrato, COUNT(*) AS cnt
FROM dbo.Padron
GROUP BY EstadoContrato
ORDER BY cnt DESC;
GO

PRINT '[016] Migración completada exitosamente.';
GO

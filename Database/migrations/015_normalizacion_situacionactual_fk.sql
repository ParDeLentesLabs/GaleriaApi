-- =============================================================
-- MIGRACIÓN 015 — Normalización Fase 1: SituacionActual FK real
-- Ejecutar en: GaleriaDev, GaleriaQA, Producción (en ese orden)
-- Autor: Refactoring normalización 2026-09-03
-- =============================================================

-- ---------------------------------------------------------------
-- 1. Agregar columna PadronId a SituacionActual (nullable)
-- ---------------------------------------------------------------
IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'SituacionActual' AND COLUMN_NAME = 'PadronId'
)
BEGIN
    ALTER TABLE dbo.SituacionActual ADD PadronId INT NULL;
    PRINT '[015] Columna SituacionActual.PadronId agregada.';
END
ELSE
    PRINT '[015] SituacionActual.PadronId ya existe — skip.';
GO

-- ---------------------------------------------------------------
-- 2. Poblar PadronId: match por Puesto=Tienda + EmpresaId
--    Tomamos el PadronId más reciente (DESC) con BorradoLogico=0
-- ---------------------------------------------------------------
UPDATE sa
SET sa.PadronId = p.PadronId
FROM dbo.SituacionActual sa
CROSS APPLY (
    SELECT TOP 1 PadronId
    FROM dbo.Padron
    WHERE Puesto      = sa.Tienda
      AND EmpresaId   = sa.EmpresaId
      AND BorradoLogico = 0
      AND Situacion IN ('ACTUAL', 'VENCIDO')
    ORDER BY PadronId DESC
) p
WHERE sa.PadronId IS NULL;

PRINT '[015] PadronId poblado en SituacionActual: ' + CAST(@@ROWCOUNT AS VARCHAR) + ' filas actualizadas.';
GO

-- ---------------------------------------------------------------
-- 3. Archivar registros huérfanos (sin Padrón activo encontrado)
-- ---------------------------------------------------------------
IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.TABLES
    WHERE TABLE_NAME = 'SituacionActual_Archivo'
)
BEGIN
    SELECT *
    INTO dbo.SituacionActual_Archivo
    FROM dbo.SituacionActual
    WHERE PadronId IS NULL;

    PRINT '[015] Tabla SituacionActual_Archivo creada con ' + CAST(@@ROWCOUNT AS VARCHAR) + ' huérfanas archivadas.';
END
ELSE
    PRINT '[015] SituacionActual_Archivo ya existe — skip.';
GO

-- ---------------------------------------------------------------
-- 4. FK constraint PadronId → Padron.PadronId (nullable = no rompe huérfanas)
-- ---------------------------------------------------------------
IF NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE name = 'FK_SituacionActual_Padron'
)
BEGIN
    ALTER TABLE dbo.SituacionActual
    ADD CONSTRAINT FK_SituacionActual_Padron
    FOREIGN KEY (PadronId) REFERENCES dbo.Padron(PadronId);
    PRINT '[015] FK FK_SituacionActual_Padron creada.';
END
ELSE
    PRINT '[015] FK ya existe — skip.';
GO

-- ---------------------------------------------------------------
-- 5. Vista vTiendaEstado — fuente única de verdad del estado de tienda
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
    CASE
        WHEN p.PadronId IS NULL             THEN 'LIBRE'
        WHEN p.Situacion = 'ACTUAL'         THEN 'ACTUAL'
        WHEN p.Situacion = 'VENCIDO'        THEN 'VENCIDO'
        ELSE 'LIBRE'
    END                AS Situacion,
    CASE
        WHEN p.PadronId IS NULL THEN 'S'
        ELSE 'N'
    END                AS EsLibre
FROM dbo.Tienda t
LEFT JOIN dbo.Padron p
    ON  p.TiendaId      = t.TiendaId
    AND p.BorradoLogico = 0
    AND p.Situacion     IN ('ACTUAL', 'VENCIDO')
LEFT JOIN dbo.Inquilino i
    ON i.InquilinoId = p.InquilinoId;
GO
PRINT '[015] Vista vTiendaEstado creada/actualizada.';
GO

-- ---------------------------------------------------------------
-- 6. Vista vEstadoFinanciero — SituacionActual con FK real
-- ---------------------------------------------------------------
CREATE OR ALTER VIEW dbo.vEstadoFinanciero AS
SELECT
    sa.SituacionActualId,
    sa.EmpresaId,
    sa.PadronId,
    sa.Tienda          AS CodigoTiendaLegacy,
    p.Puesto           AS CodigoTienda,
    t.Codigo           AS TiendaCodigo,
    i.Nombre           AS NombreInquilino,
    sa.Reg,
    sa.Area,
    sa.Situacion,
    sa.FechaInicio,
    sa.FechaFin,
    sa.Meses,
    sa.Mensual,
    sa.TotalSoles,
    sa.TotalDolares,
    sa.ACuenta,
    sa.SaldoSoles,
    sa.SaldoDolares,
    sa.R1, sa.R2, sa.R3,
    sa.R3Soles, sa.R3Dolares,
    sa.Periodo,
    sa.Vencimiento,
    sa.Estado,
    sa.CreatedAt
FROM dbo.SituacionActual sa
LEFT JOIN dbo.Padron   p ON p.PadronId     = sa.PadronId
LEFT JOIN dbo.Tienda   t ON t.TiendaId     = p.TiendaId
LEFT JOIN dbo.Inquilino i ON i.InquilinoId = p.InquilinoId;
GO
PRINT '[015] Vista vEstadoFinanciero creada/actualizada.';
GO

PRINT '[015] Migración completada exitosamente.';
GO

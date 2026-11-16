-- =============================================================
-- MIGRACIÓN 017 — Normalización Fase 5: PadronLectura
-- Extrae lecturas de medidores de Padrón a tabla propia
-- Ejecutar después de 016
-- =============================================================

-- ---------------------------------------------------------------
-- 1. Crear tabla PadronLectura
-- ---------------------------------------------------------------
IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.TABLES
    WHERE TABLE_NAME = 'PadronLectura'
)
BEGIN
    CREATE TABLE dbo.PadronLectura (
        PadronLecturaId  INT IDENTITY(1,1) NOT NULL,
        PadronId         INT NOT NULL,
        Anno             INT NOT NULL,
        Mes              NVARCHAR(10) NOT NULL,
        -- Luz
        Luz              DECIMAL(18,2) NULL,
        LecturaAnterior  DECIMAL(18,2) NULL,
        LecturaActual    DECIMAL(18,2) NULL,
        Consumo          DECIMAL(18,2) NULL,
        MarcaLuz         NVARCHAR(2)   NULL,
        ReciboLuz        NVARCHAR(10)  NULL,
        -- Agua
        LecturaAnteriorAgua DECIMAL(18,2) NULL,
        LecturaActualAgua   DECIMAL(18,2) NULL,
        ConsumoAgua      DECIMAL(18,2) NULL,
        Agua             DECIMAL(18,2) NULL,
        MarcaAgua        NVARCHAR(5)   NULL,
        -- Totales
        CargoFijo        DECIMAL(18,2) NULL,
        Redondeo         DECIMAL(18,2) NULL,
        TotalFactura     DECIMAL(18,2) NULL,
        -- Auditoría
        FechaCreacion    DATETIME2     NOT NULL DEFAULT GETDATE(),
        FechaModificacion DATETIME2    NULL,
        CONSTRAINT PK_PadronLectura PRIMARY KEY (PadronLecturaId),
        CONSTRAINT FK_PadronLectura_Padron
            FOREIGN KEY (PadronId) REFERENCES dbo.Padron(PadronId),
        CONSTRAINT UQ_PadronLectura_PadronAnnoMes
            UNIQUE (PadronId, Anno, Mes)
    );
    PRINT '[017] Tabla PadronLectura creada.';
END
ELSE
    PRINT '[017] PadronLectura ya existe — skip creación.';
GO

-- ---------------------------------------------------------------
-- 2. Migrar lecturas existentes de Padron → PadronLectura
--    Solo registros con datos de luz o agua y Anno definido
-- ---------------------------------------------------------------
INSERT INTO dbo.PadronLectura (
    PadronId, Anno, Mes,
    Luz, LecturaAnterior, LecturaActual, Consumo, MarcaLuz, ReciboLuz,
    LecturaAnteriorAgua, LecturaActualAgua, ConsumoAgua, Agua, MarcaAgua,
    CargoFijo, Redondeo, TotalFactura
)
SELECT
    PadronId,
    ISNULL(Anno, YEAR(GETDATE())),
    ISNULL(NULLIF(Mes, ''), 'SIN-MES'),
    Luz,
    LecturaAnterior,
    LecturaActual,
    Consumo,
    MarcaLuz,
    ReciboLuz,
    LecturaAnterior1,   -- agua anterior
    LecturaActual1,     -- agua actual (campo Padron legacy)
    ConsumoAgua,
    Agua,
    MarcaAgua,
    CargoFijo,
    Redondeo,
    TotalFactura
FROM dbo.Padron
WHERE BorradoLogico = 0
  AND (
      Luz IS NOT NULL
   OR LecturaAnterior IS NOT NULL
   OR ConsumoAgua IS NOT NULL
   OR LecturaAnterior1 IS NOT NULL
  )
  AND NOT EXISTS (
      SELECT 1 FROM dbo.PadronLectura pl
      WHERE pl.PadronId = Padron.PadronId
        AND pl.Anno = ISNULL(Padron.Anno, YEAR(GETDATE()))
        AND pl.Mes  = ISNULL(NULLIF(Padron.Mes, ''), 'SIN-MES')
  );

PRINT '[017] Lecturas migradas desde Padron: ' + CAST(@@ROWCOUNT AS VARCHAR) + ' filas.';
GO

-- ---------------------------------------------------------------
-- 3. Verificación final
-- ---------------------------------------------------------------
SELECT
    'PadronLectura total' AS descripcion,
    COUNT(*) AS cantidad
FROM dbo.PadronLectura
UNION ALL
SELECT
    'Padron con lecturas (origen)',
    COUNT(*)
FROM dbo.Padron
WHERE BorradoLogico = 0
  AND (Luz IS NOT NULL OR ConsumoAgua IS NOT NULL);
GO

PRINT '[017] Migración completada exitosamente.';
GO

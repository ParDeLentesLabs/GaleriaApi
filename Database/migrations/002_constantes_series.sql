-- ============================================================
-- Migración 002: Tablas Constantes y SeriesRecibo
-- Equivale a: consta.DBF + serie.DBF (FoxPro)
-- Correr manualmente en GaleriaDev y GaleriaQA
-- ============================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- ── 1. dbo.Constantes ─────────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Constantes' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Constantes (
        ConstanteId       INT IDENTITY(1,1) NOT NULL,
        EmpresaId         INT NOT NULL,
        Clave             NVARCHAR(50)  NOT NULL,
        Valor             NVARCHAR(500) NOT NULL DEFAULT '',
        Descripcion       NVARCHAR(200) NOT NULL DEFAULT '',
        Grupo             NVARCHAR(50)  NOT NULL DEFAULT 'GENERAL',
        FechaModificacion DATETIME      NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT PK_Constantes PRIMARY KEY (ConstanteId),
        CONSTRAINT UX_Constantes_Empresa_Clave UNIQUE (EmpresaId, Clave),
        CONSTRAINT FK_Constantes_Empresa FOREIGN KEY (EmpresaId)
            REFERENCES dbo.Empresa(EmpresaId)
    );
    PRINT 'Tabla dbo.Constantes creada.';

    -- Seed de constantes por defecto para cada empresa existente
    INSERT INTO dbo.Constantes (EmpresaId, Clave, Valor, Descripcion, Grupo)
    SELECT e.EmpresaId, c.Clave, c.Valor, c.Descripcion, c.Grupo
    FROM dbo.Empresa e
    CROSS JOIN (VALUES
        ('RUC',               '',       'RUC de la empresa',                    'EMPRESA'),
        ('RAZON_SOCIAL',      '',       'Razón social',                         'EMPRESA'),
        ('DIRECCION',         '',       'Dirección fiscal',                     'EMPRESA'),
        ('TELEFONO',          '',       'Teléfono de contacto',                 'EMPRESA'),
        ('IGV_PCT',           '18.00',  'Porcentaje de IGV (%)',                'TRIBUTOS'),
        ('MONEDA_DEFECTO',    'SOLES',  'Moneda por defecto (SOLES/DOLARES)',   'OPERACION'),
        ('DIAS_VENC_AVISO',   '30',     'Días antes del vencimiento para aviso','OPERACION')
    ) AS c(Clave, Valor, Descripcion, Grupo)
    WHERE e.Activo = 1;

    PRINT CONCAT('Constantes seed insertadas: ', @@ROWCOUNT);
END
ELSE
    PRINT 'Tabla dbo.Constantes ya existe.';
GO

-- ── 2. dbo.SeriesRecibo ───────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'SeriesRecibo' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.SeriesRecibo (
        SerieId        INT IDENTITY(1,1) NOT NULL,
        EmpresaId      INT          NOT NULL,
        Codigo         NVARCHAR(10) NOT NULL,
        Descripcion    NVARCHAR(100) NOT NULL DEFAULT '',
        Prefijo        NVARCHAR(10)  NOT NULL DEFAULT '',
        NumeroActual   INT           NOT NULL DEFAULT 0,
        Activa         BIT           NOT NULL DEFAULT 1,
        FechaCreacion  DATETIME      NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT PK_SeriesRecibo PRIMARY KEY (SerieId),
        CONSTRAINT UX_SeriesRecibo_Empresa_Codigo UNIQUE (EmpresaId, Codigo),
        CONSTRAINT FK_SeriesRecibo_Empresa FOREIGN KEY (EmpresaId)
            REFERENCES dbo.Empresa(EmpresaId)
    );
    PRINT 'Tabla dbo.SeriesRecibo creada.';

    -- Seed series por defecto
    INSERT INTO dbo.SeriesRecibo (EmpresaId, Codigo, Descripcion, Prefijo, NumeroActual)
    SELECT e.EmpresaId, s.Codigo, s.Descripcion, s.Prefijo, s.NumeroActual
    FROM dbo.Empresa e
    CROSS JOIN (VALUES
        ('CO', 'Cobros Alquiler',       'CO', 0),
        ('CM', 'Cobros Mantenimiento',  'CM', 0),
        ('EG', 'Egresos Caja',          'EG', 0),
        ('GS', 'Gastos',                'GS', 0)
    ) AS s(Codigo, Descripcion, Prefijo, NumeroActual)
    WHERE e.Activo = 1;

    PRINT CONCAT('Series seed insertadas: ', @@ROWCOUNT);
END
ELSE
    PRINT 'Tabla dbo.SeriesRecibo ya existe.';
GO

PRINT 'Migración 002 completada.';
GO

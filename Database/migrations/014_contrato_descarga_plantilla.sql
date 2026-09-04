-- ============================================================
-- Migración 014: Generación de contratos Word/PDF
-- Tablas: ContratoDescarga, PlantillaContrato
-- ============================================================

-- 1. Registro de descargas de contratos
IF NOT EXISTS (
    SELECT 1 FROM sys.tables WHERE name = 'ContratoDescarga' AND schema_id = SCHEMA_ID('dbo')
)
BEGIN
    CREATE TABLE dbo.ContratoDescarga (
        Id            INT           IDENTITY(1,1) NOT NULL,
        EmpresaId     INT           NOT NULL,
        PadronId      INT           NOT NULL,
        TipoArchivo   NVARCHAR(10)  NOT NULL,   -- 'WORD' | 'PDF'
        FechaDescarga DATETIME2     NOT NULL CONSTRAINT DF_ContratoDescarga_Fecha DEFAULT SYSUTCDATETIME(),
        Usuario       NVARCHAR(150) NULL,
        CONSTRAINT PK_ContratoDescarga PRIMARY KEY (Id),
        CONSTRAINT CK_ContratoDescarga_Tipo CHECK (TipoArchivo IN ('WORD','PDF'))
    );

    CREATE INDEX IX_ContratoDescarga_Empresa_Padron
        ON dbo.ContratoDescarga (EmpresaId, PadronId);

    PRINT 'Tabla ContratoDescarga creada.';
END
ELSE
    PRINT 'Tabla ContratoDescarga ya existe.';
GO

-- 2. Plantilla editable de contrato por empresa
IF NOT EXISTS (
    SELECT 1 FROM sys.tables WHERE name = 'PlantillaContrato' AND schema_id = SCHEMA_ID('dbo')
)
BEGIN
    CREATE TABLE dbo.PlantillaContrato (
        Id                INT           IDENTITY(1,1) NOT NULL,
        EmpresaId         INT           NOT NULL,
        Clausulas         NVARCHAR(MAX) NOT NULL,   -- JSON: [{Numero, Cuerpo}]
        FechaModificacion DATETIME2     NOT NULL CONSTRAINT DF_PlantillaContrato_Fecha DEFAULT SYSUTCDATETIME(),
        ModificadoPor     NVARCHAR(150) NULL,
        CONSTRAINT PK_PlantillaContrato  PRIMARY KEY (Id),
        CONSTRAINT UQ_PlantillaContrato_Empresa UNIQUE (EmpresaId)
    );

    PRINT 'Tabla PlantillaContrato creada.';
END
ELSE
    PRINT 'Tabla PlantillaContrato ya existe.';
GO

PRINT 'Migración 014 completada.';

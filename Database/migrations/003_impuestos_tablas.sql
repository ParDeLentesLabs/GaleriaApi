-- ============================================================
-- Migración 003: Tablas módulo Impuestos (arrendamiento SUNAT)
-- Equivale a: iconsta.DBF + periodo.DBF + arren.DBF (FoxPro)
-- Correr manualmente en GaleriaDev y GaleriaQA
-- ============================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- ── 1. dbo.ConstantesImpuesto ─────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ConstantesImpuesto' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.ConstantesImpuesto (
        ConstanteImpuestoId INT IDENTITY(1,1) NOT NULL,
        EmpresaId           INT           NOT NULL,
        PorcentajeRenta     DECIMAL(5,2)  NOT NULL DEFAULT 5.00,
        PorcentajeIGV       DECIMAL(5,2)  NOT NULL DEFAULT 18.00,
        UIT                 DECIMAL(10,2) NOT NULL DEFAULT 5150.00,
        TasaRetencion       DECIMAL(5,2)  NOT NULL DEFAULT 3.00,
        Observacion         NVARCHAR(500) NOT NULL DEFAULT '',
        FechaModificacion   DATETIME      NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT PK_ConstantesImpuesto PRIMARY KEY (ConstanteImpuestoId),
        CONSTRAINT UX_ConstantesImpuesto_Empresa UNIQUE (EmpresaId),
        CONSTRAINT FK_ConstantesImpuesto_Empresa FOREIGN KEY (EmpresaId)
            REFERENCES dbo.Empresa(EmpresaId)
    );

    -- Seed por empresa
    INSERT INTO dbo.ConstantesImpuesto (EmpresaId)
    SELECT EmpresaId FROM dbo.Empresa WHERE Activo = 1;

    PRINT CONCAT('Tabla dbo.ConstantesImpuesto creada. Registros: ', @@ROWCOUNT);
END
ELSE
    PRINT 'Tabla dbo.ConstantesImpuesto ya existe.';
GO

-- ── 2. dbo.PeriodosImpuesto ───────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'PeriodosImpuesto' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.PeriodosImpuesto (
        PeriodoId     INT IDENTITY(1,1) NOT NULL,
        EmpresaId     INT          NOT NULL,
        Anio          INT          NOT NULL,
        Mes           INT          NOT NULL,
        Descripcion   NVARCHAR(100) NOT NULL DEFAULT '',
        Estado        NVARCHAR(20)  NOT NULL DEFAULT 'ABIERTO',
        FechaCreacion DATETIME      NOT NULL DEFAULT GETUTCDATE(),
        FechaCierre   DATETIME          NULL,
        CONSTRAINT PK_PeriodosImpuesto PRIMARY KEY (PeriodoId),
        CONSTRAINT UX_PeriodosImpuesto_EmpresaMesPeriodo UNIQUE (EmpresaId, Anio, Mes),
        CONSTRAINT FK_PeriodosImpuesto_Empresa FOREIGN KEY (EmpresaId)
            REFERENCES dbo.Empresa(EmpresaId),
        CONSTRAINT CK_PeriodosImpuesto_Mes   CHECK (Mes BETWEEN 1 AND 12),
        CONSTRAINT CK_PeriodosImpuesto_Anio  CHECK (Anio BETWEEN 2000 AND 2100),
        CONSTRAINT CK_PeriodosImpuesto_Estado CHECK (Estado IN ('ABIERTO','CERRADO'))
    );
    PRINT 'Tabla dbo.PeriodosImpuesto creada.';
END
ELSE
    PRINT 'Tabla dbo.PeriodosImpuesto ya existe.';
GO

-- ── 3. dbo.Arrendamiento ──────────────────────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Arrendamiento' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Arrendamiento (
        ArrendamientoId INT IDENTITY(1,1) NOT NULL,
        EmpresaId       INT           NOT NULL,
        PeriodoId       INT           NOT NULL,
        Tienda          NVARCHAR(20)  NOT NULL,
        Nombre          NVARCHAR(200) NOT NULL DEFAULT '',
        Piso            NVARCHAR(50)  NOT NULL DEFAULT '',
        MontoBruto      DECIMAL(12,2) NOT NULL DEFAULT 0,
        IGV             DECIMAL(12,2) NOT NULL DEFAULT 0,
        MontoNeto       DECIMAL(12,2) NOT NULL DEFAULT 0,
        ImpuestoRenta   DECIMAL(12,2) NOT NULL DEFAULT 0,
        Estado          NVARCHAR(20)  NOT NULL DEFAULT 'CALCULADO',
        FechaCalculo    DATETIME      NOT NULL DEFAULT GETUTCDATE(),
        CONSTRAINT PK_Arrendamiento PRIMARY KEY (ArrendamientoId),
        CONSTRAINT UX_Arrendamiento_Periodo_Tienda UNIQUE (PeriodoId, Tienda),
        CONSTRAINT FK_Arrendamiento_Empresa FOREIGN KEY (EmpresaId)
            REFERENCES dbo.Empresa(EmpresaId),
        CONSTRAINT FK_Arrendamiento_Periodo FOREIGN KEY (PeriodoId)
            REFERENCES dbo.PeriodosImpuesto(PeriodoId)
    );

    CREATE INDEX IX_Arrendamiento_Empresa_Periodo ON dbo.Arrendamiento (EmpresaId, PeriodoId);
    PRINT 'Tabla dbo.Arrendamiento creada.';
END
ELSE
    PRINT 'Tabla dbo.Arrendamiento ya existe.';
GO

PRINT 'Migración 003 completada.';
GO
